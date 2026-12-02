using Ollo.Audio;
using Ollo.Catalog;
using Ollo.Index;
using Ollo.Machines;
using Ollo.Summaries;
using Ollo.Trains.Brief;

namespace Ollo.Live.Agenda;

/// <summary>Reads a project's <see cref="ProjectMemory"/> from its summaries and search indexes.</summary>
public sealed class ProjectMemories(MeetingCatalog catalog, MeetingPaths paths, MeetingIndexer indexer)
{
    /// <summary>How many of the project's meetings recall searches.</summary>
    public const int RecallMeetings = 10;

    public async Task<ProjectMemory> Load(string projectKey, CancellationToken ct)
    {
        var brief = await ProjectBrief.Read(catalog, paths, projectKey, ct).ConfigureAwait(false);
        var view = await catalog.Timeline(ct).ConfigureAwait(false);
        var corrector = await catalog.Corrector(ct).ConfigureAwait(false);
        var items = new List<RememberedItem>();
        var recent = new List<RememberedItem>();
        var meetings = view.Meetings
            .Where(m => string.Equals(m.ProjectKey, projectKey, StringComparison.Ordinal) && string.Equals(m.State, nameof(MeetingState.Summarized), StringComparison.Ordinal))
            .Take(RecallMeetings)
            .ToList();
        for (var i = 0; i < meetings.Count; i++)
        {
            var m = meetings[i];
            if (corrector.Fix(await Stored.Read(paths.Summary(m.Sha256), ct).ConfigureAwait(false)) is not { } summary)
                continue;
            var from = new EarlierMeetingRef(m.Sha256, m.Title ?? Path.GetFileNameWithoutExtension(m.FileName), m.RecordedAt ?? m.AnnouncedAt);
            var index = await MeetingIndex.Read(paths.Index(m.Sha256), indexer.Model, ct).ConfigureAwait(false);
            var vectors = new Dictionary<string, float[]>(StringComparer.Ordinal);
            foreach (var item in index?.Items.Where(x => x.Kind is MeetingIndex.Decision or MeetingIndex.Action) ?? [])
                vectors.TryAdd(item.Text, item.Vector);
            var notes = Reviewing.WithoutDismissed(summary.Notes, m.Reviewed);
            var decisions = notes.Decisions
                .Where((_, d) => notes.EvidenceOfDecision(d)?.Maybe != true)
                .Select(d => new RememberedItem(AgendaKinds.Decision, d, from, vectors.GetValueOrDefault(d)))
                .ToList();
            items.AddRange(decisions);
            if (i < ProjectBrief.DecisionMeetings)
                recent.AddRange(decisions);
            items.AddRange(notes.ActionItems
                .Where(a => a.Evidence?.Maybe != true)
                .Select(a => new RememberedItem(AgendaKinds.Action, $"{SpeakerName.For(m.SpeakerNames, a.Owner)}: {a.Task}", from, vectors.GetValueOrDefault($"{a.Owner}: {a.Task}"))));
        }
        return new ProjectMemory(projectKey, brief, recent, items);
    }

    /// <summary>A vector for what is being said now, as a search query; null without an embedding model, or if it fails.</summary>
    public async Task<float[]?> Query(string lines, CancellationToken ct)
    {
        try
        {
            return (await indexer.Queries([Queries.ForRecall(lines)], ct).ConfigureAwait(false))?.FirstOrDefault();
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // Matched by words instead.
            return null;
        }
    }
}
