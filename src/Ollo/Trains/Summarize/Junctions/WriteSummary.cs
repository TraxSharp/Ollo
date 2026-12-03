using System.Text;
using System.Text.Json;
using Ollo.Audio;
using Ollo.Catalog;
using Ollo.Summaries;
using Trax.Effect.Services.EffectJunction;

namespace Ollo.Trains.Summarize.Junctions;

/// <summary>Writes the checked summary as JSON (for the page) and Markdown (the note), named by the hash.</summary>
public class WriteSummary(MeetingPaths paths, ModelClient model, TimeProvider clock) : EffectJunction<Review, SummarizeOutput>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true, RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true };

    public override async Task<SummarizeOutput> Run(Review input)
    {
        var summary = new MeetingSummary
        {
            Notes = input.Notes,
            Model = model.Model,
            Where = model.Where,
            Provider = model.Provider,
            Parts = input.Parts,
            MadeAt = clock.GetUtcNow(),
            FollowUps = [.. input.FollowUps],
            Reversals = [.. input.Reversals],
            Suggestions = [.. input.Suggestions],
            SuggestedProject = input.SuggestedProject,
            References = [.. input.References],
            Skipped = input.Skipped.Count == 0 ? null : [.. input.Skipped],
        };
        await AtomicFile.WriteAllTextAsync(paths.Summary(input.Sha256), JsonSerializer.Serialize(summary, Json), CancellationToken).ConfigureAwait(false);
        await AtomicFile.WriteAllTextAsync(paths.SummaryMarkdown(input.Sha256), Markdown(input.Notes), CancellationToken).ConfigureAwait(false);
        return new SummarizeOutput { Gist = input.Notes.Gist.Trim(), Parts = input.Parts };
    }

    public static string Markdown(MeetingNotes notes)
    {
        var sb = new StringBuilder();
        sb.Append("> ").Append(notes.Gist.Trim()).Append("\n\n").Append(notes.Summary.Trim()).Append('\n');
        foreach (var s in notes.Sections ?? [])
            Section(sb, s.Name, s.Items);
        Section(sb, "Decisions", notes.Decisions.Where((_, i) => notes.EvidenceOfDecision(i)?.Maybe != true).ToList());
        Section(sb, "Action items", notes.ActionItems.Where(a => a.Evidence?.Maybe != true).Select(a => $"**{a.Owner}**: {a.Task}").ToList());
        Section(sb, "Open questions", notes.Questions);
        var maybe = notes.Decisions.Where((_, i) => notes.EvidenceOfDecision(i)?.Maybe == true).Select(d => $"Decision: {d}")
            .Concat(notes.ActionItems.Where(a => a.Evidence?.Maybe == true).Select(a => $"Action item: **{a.Owner}**: {a.Task}"))
            .ToList();
        Section(sb, "Maybe (not clearly in the transcript)", maybe);
        return sb.ToString();
    }

    private static void Section(StringBuilder sb, string title, IReadOnlyList<string> items)
    {
        if (items.Count == 0)
            return;
        sb.Append("\n## ").Append(title).Append('\n');
        foreach (var item in items)
            sb.Append("- ").Append(item.Trim()).Append('\n');
    }
}
