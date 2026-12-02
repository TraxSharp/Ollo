using Ollo.Audio;
using Ollo.Catalog;
using Ollo.Machines;
using Ollo.Summaries;

namespace Ollo.Trains.Brief;

/// <summary>
/// A project's brief: open items from its last six summarized meetings, decisions from the last three. What the page's
/// Brief shows (<see cref="BriefTrain"/>), and what the live agenda ticks off as the meeting goes.
/// </summary>
public static class ProjectBrief
{
    public const int ItemMeetings = 6;
    public const int DecisionMeetings = 3;
    public const int MostItems = 20;

    public static async Task<BriefView> Read(MeetingCatalog catalog, MeetingPaths paths, string projectKey, CancellationToken ct)
    {
        var view = await catalog.Timeline(ct).ConfigureAwait(false);
        var corrector = await catalog.Corrector(ct).ConfigureAwait(false);
        var open = new List<BriefItem>();
        var decisions = new List<BriefItem>();
        var meetings = view.Meetings
            .Where(m => string.Equals(m.ProjectKey, projectKey, StringComparison.Ordinal) && string.Equals(m.State, nameof(MeetingState.Summarized), StringComparison.Ordinal))
            .Take(ItemMeetings)
            .ToList();
        for (var i = 0; i < meetings.Count; i++)
        {
            var m = meetings[i];
            if (corrector.Fix(await Stored.Read(paths.Summary(m.Sha256), ct).ConfigureAwait(false)) is not { } summary)
                continue;
            var title = m.Title ?? Path.GetFileNameWithoutExtension(m.FileName);
            var date = m.RecordedAt ?? m.AnnouncedAt;
            var done = new HashSet<string>(m.Done, StringComparer.OrdinalIgnoreCase);
            var notes = Reviewing.WithoutDismissed(summary.Notes, m.Reviewed);
            open.AddRange(notes.ActionItems
                .Where(a => a.Evidence?.Maybe != true && !done.Contains(a.Task.Trim()))
                .Select(a => new BriefItem { Sha256 = m.Sha256, Title = title, Date = date, Owner = SpeakerName.For(m.SpeakerNames, a.Owner), Text = a.Task }));
            if (i < DecisionMeetings)
                decisions.AddRange(notes.Decisions
                    .Where((_, d) => notes.EvidenceOfDecision(d)?.Maybe != true)
                    .Select(d => new BriefItem { Sha256 = m.Sha256, Title = title, Date = date, Text = d }));
        }
        return new BriefView { OpenItems = open.Take(MostItems).ToList(), Decisions = decisions };
    }
}
