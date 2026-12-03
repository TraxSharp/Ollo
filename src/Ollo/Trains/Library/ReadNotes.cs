using Ollo.Audio;
using Ollo.Catalog;
using Ollo.Summaries;
using Trax.Core.Junction;

namespace Ollo.Trains.Library;

public class ReadNotes(MeetingCatalog catalog, MeetingPaths paths) : Junction<NotesInput, NotesView>
{
    public override async Task<NotesView> Run(NotesInput input)
    {
        var view = await catalog.Timeline(CancellationToken).ConfigureAwait(false);
        var corrector = await catalog.Corrector(CancellationToken).ConfigureAwait(false);
        var list = new List<MeetingNotesView>();
        foreach (var m in view.Meetings.Where(m => !string.Equals(m.State, "Discarded", StringComparison.Ordinal)))
        {
            if (await Stored.Read(paths.Summary(m.Sha256), CancellationToken).ConfigureAwait(false) is not { } raw)
                continue;
            var done = new HashSet<string>(m.Done, StringComparer.OrdinalIgnoreCase);
            // Ticked by its text as shown, which is the corrected text (or the original, if ticked before the rule).
            var rawTasks = raw.Notes.ActionItems.Select(a => a.Task.Trim()).ToList();
            var all = corrector.Fix(raw)?.Notes ?? raw.Notes;
            // What you dismissed after the meeting is left out; ToReview counts what you haven't looked at yet.
            var n = Reviewing.WithoutDismissed(all, m.Reviewed);
            list.Add(new MeetingNotesView
            {
                Sha256 = m.Sha256,
                Gist = n.Gist,
                Summary = n.Summary,
                Decisions = n.Decisions,
                DecisionNotes = Views.Decisions(n),
                ActionItems = n.ActionItems
                    .Select(a => new ActionView
                    {
                        Owner = a.Owner,
                        Task = a.Task,
                        Done = done.Contains(a.Task.Trim()) || done.Contains(RawTask(all, rawTasks, a)),
                        At = a.Evidence?.At,
                        Maybe = a.Evidence?.Maybe == true,
                    })
                    .ToList(),
                Questions = n.Questions,
                ToReview = Reviewing.ToReview(all, m.Reviewed),
                FollowUps = raw.FollowUps ?? [],
                Reversals = raw.Reversals ?? [],
                SuggestedProject = m.ProjectKey is null ? raw.SuggestedProject : null,
            });
        }
        return new NotesView { Meetings = list };
    }

    /// <summary>The action item's text before corrections (what an older tick matched).</summary>
    private static string RawTask(MeetingNotes all, List<string> rawTasks, ActionItem item)
    {
        var i = all.ActionItems.ToList().IndexOf(item);
        return i >= 0 && i < rawTasks.Count ? rawTasks[i] : item.Task.Trim();
    }
}
