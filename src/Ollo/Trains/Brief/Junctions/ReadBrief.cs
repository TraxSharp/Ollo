using Ollo.Audio;
using Ollo.Catalog;
using Ollo.Machines;
using Ollo.Summaries;
using Trax.Core.Junction;

namespace Ollo.Trains.Brief.Junctions;

/// <summary>Reads the project's last summarized meetings: open items from the last six, decisions from the last three.</summary>
public class ReadBrief(MeetingCatalog catalog, MeetingPaths paths) : Junction<BriefInput, BriefView>
{
    private const int ItemMeetings = 6;
    private const int DecisionMeetings = 3;
    private const int MostItems = 20;

    public override async Task<BriefView> Run(BriefInput input)
    {
        var view = await catalog.Timeline(CancellationToken).ConfigureAwait(false);
        var corrector = await catalog.Corrector(CancellationToken).ConfigureAwait(false);
        var open = new List<BriefItem>();
        var decisions = new List<BriefItem>();
        var meetings = view.Meetings
            .Where(m => string.Equals(m.ProjectKey, input.ProjectKey, StringComparison.Ordinal) && string.Equals(m.State, nameof(MeetingState.Summarized), StringComparison.Ordinal))
            .Take(ItemMeetings)
            .ToList();
        for (var i = 0; i < meetings.Count; i++)
        {
            var m = meetings[i];
            if (corrector.Fix(await Stored.Read(paths.Summary(m.Sha256), CancellationToken).ConfigureAwait(false)) is not { } summary)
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
