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
            var n = corrector.Fix(raw)?.Notes ?? raw.Notes;
            list.Add(new MeetingNotesView
            {
                Sha256 = m.Sha256,
                Gist = n.Gist,
                Summary = n.Summary,
                Decisions = n.Decisions,
                DecisionNotes = Views.Decisions(n),
                ActionItems = n.ActionItems
                    .Select((a, i) => new ActionView
                    {
                        Owner = a.Owner,
                        Task = a.Task,
                        Done = done.Contains(a.Task.Trim()) || done.Contains(rawTasks[i]),
                        At = a.Evidence?.At,
                        Maybe = a.Evidence?.Maybe == true,
                    })
                    .ToList(),
                Questions = n.Questions,
            });
        }
        return new NotesView { Meetings = list };
    }
}
