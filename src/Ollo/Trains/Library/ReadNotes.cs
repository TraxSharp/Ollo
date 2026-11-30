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
        var list = new List<MeetingNotesView>();
        foreach (var m in view.Meetings.Where(m => !string.Equals(m.State, "Discarded", StringComparison.Ordinal)))
        {
            if (await Stored.Read(paths.Summary(m.Sha256), CancellationToken).ConfigureAwait(false) is not { } summary)
                continue;
            var done = new HashSet<string>(m.Done, StringComparer.OrdinalIgnoreCase);
            var n = summary.Notes;
            list.Add(new MeetingNotesView
            {
                Sha256 = m.Sha256,
                Gist = n.Gist,
                Summary = n.Summary,
                Decisions = n.Decisions,
                ActionItems = n.ActionItems.Select(a => new ActionView { Owner = a.Owner, Task = a.Task, Done = done.Contains(a.Task.Trim()) }).ToList(),
                Questions = n.Questions,
            });
        }
        return new NotesView { Meetings = list };
    }
}
