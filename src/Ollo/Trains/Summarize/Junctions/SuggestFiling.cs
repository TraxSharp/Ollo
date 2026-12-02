using Ollo.Audio;
using Ollo.Catalog;
using Ollo.Cloud;
using Ollo.Machines;
using Ollo.Summaries;
using Ollo.Trains.Checks.Filing;
using Trax.Core.Functional;
using Trax.Effect.Services.EffectJunction;
using Trax.Mediator.Services.TrainBus;

namespace Ollo.Trains.Summarize.Junctions;

/// <summary>
/// For a meeting filed under no project: asks <see cref="FitProjectTrain"/> about each active project that has summarized
/// meetings, and keeps the most likely one as a suggestion. The page offers it with the summarizer's title; you file it.
/// </summary>
public class SuggestFiling(ITrainBus bus, MeetingCatalog catalog, ILogger<SuggestFiling> log) : EffectJunction<Review, Unit>
{
    private const int Projects = 12;
    private const int MeetingsEach = 5;

    public override async Task<Unit> Run(Review input)
    {
        if (input.ProjectKey is not null)
            return Unit.Default;
        var view = await catalog.Timeline(CancellationToken).ConfigureAwait(false);
        var meeting = $"{input.Notes.Title}\n{input.Notes.Gist}\n{Cut(input.Notes.Summary, 1500)}";
        ProjectSuggestion? best = null;
        // Asked of the cloud model, a Keep-local project's meetings aren't part of the question.
        var candidates = view.Projects.Where(p => !p.Archived && (input.Route == ModelRoute.Local || !p.KeepLocal));
        foreach (var project in candidates.Take(Projects))
        {
            var theirs = view.Meetings
                .Where(m => string.Equals(m.ProjectKey, project.Key, StringComparison.Ordinal) && string.Equals(m.State, nameof(MeetingState.Summarized), StringComparison.Ordinal))
                .Take(MeetingsEach)
                .Select(m => $"- {m.Title ?? Path.GetFileNameWithoutExtension(m.FileName)}: {m.Gist}")
                .ToList();
            if (theirs.Count == 0)
                continue;
            var fit = new ProjectFit { Meeting = meeting, Project = project.Name, ProjectMeetings = string.Join('\n', theirs) };
            var verdict = await Checking.Try(input, "which project it belongs in", log, () => bus.RunAsync<FitVerdict>(fit, CancellationToken)).ConfigureAwait(false);
            if (verdict is { Fits: true } && verdict.Probability > (best?.Probability ?? 0))
                best = new ProjectSuggestion { Key = project.Key, Name = project.Name, Probability = verdict.Probability };
        }
        input.SuggestedProject = best;
        return Unit.Default;
    }

    private static string Cut(string text, int most) => text.Length > most ? text[..most] : text;
}
