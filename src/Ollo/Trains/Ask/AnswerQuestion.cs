using System.Text;
using System.Text.Json;
using Ollo.Audio;
using Ollo.Catalog;
using Ollo.Cloud;
using Ollo.Machines;
using Ollo.Summaries;
using Ollo.Trains.Transcribe;
using Microsoft.Extensions.Options;
using Trax.Core.Junction;

namespace Ollo.Trains.Ask;

/// <summary>
/// Picks the meetings that best match the question's words (the newest ones when none match), writes each as notes
/// and matching transcript lines within the model's budget, and asks the model, which answers and cites them.
/// </summary>
/// <remarks>
/// With the opt-in cloud model on, a question about a Keep-local project is answered by the local model; any other goes
/// to the cloud model, and Keep-local projects' meetings are left out of it (<see cref="AskView.LeftOut"/>).
/// </remarks>
public class AnswerQuestion(
    MeetingCatalog catalog,
    MeetingPaths paths,
    ModelClient model,
    Index.MeetingIndexer indexer,
    ModelPlace place,
    CloudStatus cloud,
    IOptions<OlloOptions> options
)
    : Junction<AskInput, AskView>
{
    private const int MaxMeetings = 8;
    private const int MaxQuestion = 500;

    private static readonly HashSet<string> Usable = new(StringComparer.Ordinal)
    {
        nameof(MeetingState.Transcribed), nameof(MeetingState.Summarizing), nameof(MeetingState.Summarized), nameof(MeetingState.SummarizeFailed),
    };

    private sealed record Candidate(TimelineMeeting Meeting, MeetingSummary? Summary, IReadOnlyList<TranscriptLine> Lines, double Score, IReadOnlyList<string> Passages);

    public override async Task<AskView> Run(AskInput input)
    {
        var question = input.Question.Trim();
        if (question.Length is < 3 or > MaxQuestion || question.Any(char.IsControl))
            return AskView.Refused("BAD_QUESTION");
        var route = await place.For(catalog, input.ProjectKey, CancellationToken).ConfigureAwait(false);
        if (!await Available(route).ConfigureAwait(false))
            return AskView.Refused(input.ProjectKey is not null && route == ModelRoute.Local && place.CloudOn ? "LOCAL_ONLY_UNAVAILABLE" : "MODEL_UNAVAILABLE");

        var words = QuestionWords.Of(question);
        var (chosen, leftOut) = await Choose(input.ProjectKey, words, await Query(question).ConfigureAwait(false), route).ConfigureAwait(false);
        if (chosen.Count == 0)
            return AskView.Refused("NO_MEETINGS") with { LeftOut = leftOut };

        var budget = options.Value.SummaryPartChars;
        var context = new StringBuilder();
        var used = new List<TimelineMeeting>();
        foreach (var c in chosen)
        {
            var excerpt = MeetingExcerpt.Write(used.Count + 1, c.Meeting, c.Summary, c.Lines, words, c.Passages);
            if (used.Count > 0 && context.Length + excerpt.Length > budget)
                break;
            context.Append(excerpt.Length > budget ? excerpt[..budget] : excerpt);
            used.Add(c.Meeting);
        }

        try
        {
            var answer = await model
                .Ask<ModelAnswer>(AskPrompt.System, $"Meetings:\n\n{context}\nQuestion: {question}", AskPrompt.Schema, 2048, CancellationToken)
                .ConfigureAwait(false);
            var sources = answer.Sources.Where(n => n >= 1 && n <= used.Count).Distinct().Select(n => used[n - 1])
                .Select(m => new AskSourceView { Sha256 = m.Sha256, Title = m.Title ?? Path.GetFileNameWithoutExtension(m.FileName) })
                .ToList();
            return new AskView { Answer = answer.Answer.Trim(), Sources = sources, LeftOut = leftOut, Where = model.Where, Provider = model.Provider };
        }
        catch (Exception e) when (e is HttpRequestException or InvalidDataException or JsonException or TaskCanceledException)
        {
            return AskView.Refused("MODEL_FAILED");
        }
    }

    /// <summary>Whether the model this question goes to answers: the cloud model's last check, or the local link.</summary>
    private async Task<bool> Available(ModelRoute route)
    {
        if (route == ModelRoute.Cloud)
            return cloud.Connected;
        var link = await catalog.StateOfModelLink(CancellationToken).ConfigureAwait(false);
        return link is nameof(ModelLinkState.Available) or nameof(ModelLinkState.Busy);
    }

    /// <summary>The question as a vector, or null without an embedding model (or when it fails: then words alone).</summary>
    private async Task<float[]?> Query(string question)
    {
        try
        {
            return (await indexer.Queries([Index.Queries.ForMeetings(question)], CancellationToken).ConfigureAwait(false))?[0];
        }
        catch (Exception e) when (e is HttpRequestException or InvalidDataException or JsonException or TaskCanceledException)
        {
            return null;
        }
    }

    /// <summary>
    /// The meetings that best match: by the question's words, and with an embedding model also by meaning (the closest
    /// passage of each meeting counts most, and the three closest go to the model).
    /// </summary>
    /// <remarks>Asked of the cloud model, a Keep-local project's meetings are left out: the count says how many.</remarks>
    private async Task<(List<Candidate> Chosen, int LeftOut)> Choose(string? projectKey, IReadOnlyList<string> words, float[]? query, ModelRoute route)
    {
        var view = await catalog.Timeline(CancellationToken).ConfigureAwait(false);
        var corrector = await catalog.Corrector(CancellationToken).ConfigureAwait(false);
        var local = view.Projects.Where(p => p.KeepLocal).Select(p => p.Key).ToHashSet(StringComparer.Ordinal);
        var inScope = view.Meetings.Where(m => Usable.Contains(m.State) && (projectKey is null || string.Equals(m.ProjectKey, projectKey, StringComparison.Ordinal))).ToList();
        var allowed = route == ModelRoute.Local ? inScope : inScope.Where(m => m.ProjectKey is null || !local.Contains(m.ProjectKey)).ToList();
        var candidates = new List<Candidate>();
        foreach (var m in allowed)
        {
            var summary = corrector.Fix(await Stored.Read(paths.Summary(m.Sha256), CancellationToken).ConfigureAwait(false));
            var lines = corrector.Fix(await Lines(m.Sha256).ConfigureAwait(false));
            var score = (double)MeetingExcerpt.Score(m, summary, lines, words);
            IReadOnlyList<string> passages = [];
            if (query is not null && await Index.MeetingIndex.Read(paths.Index(m.Sha256), indexer.Model, CancellationToken).ConfigureAwait(false) is { } index)
            {
                var near = index.Nearest(query, Index.MeetingIndex.Turns, atLeast: 0.3, take: 3).ToList();
                var best = index.Items.Select(i => Index.Vectors.Similarity(query, i.Vector)).DefaultIfEmpty(0).Max();
                score = best >= 0.3 ? best * 100 + score : score;
                passages = near.Select(n => corrector.Fix(n.Item.Text)).ToList();
            }
            candidates.Add(new Candidate(m, summary, lines, score, passages));
        }
        // Timeline order is newest first, so equal scores (or none) keep the newest meetings.
        var matching = candidates.Where(c => c.Score > 0).OrderByDescending(c => c.Score).ToList();
        return ((matching.Count > 0 ? matching : candidates).Take(MaxMeetings).ToList(), inScope.Count - allowed.Count);
    }

    /// <summary>The transcript; empty when there is none, or it does not parse (one bad file never stops the rest).</summary>
    private Task<IReadOnlyList<TranscriptLine>> Lines(string sha) => StoredTranscript.Read(paths.TranscriptJson(sha), CancellationToken);
}
