using Ollo.Catalog;
using Ollo.Machines;
using Trax.Core.Junction;

namespace Ollo.Trains.Notes.Junctions;

public class ListPendingNotes(MeetingCatalog catalog) : Junction<PendingNotesInput, PendingNotesView>
{
    public override async Task<PendingNotesView> Run(PendingNotesInput input) =>
        new()
        {
            Notes = (await catalog.Notes(CancellationToken).ConfigureAwait(false))
                .Where(n => string.Equals(n.State, nameof(NoteState.Offered), StringComparison.Ordinal))
                .Select(n => new PendingNoteView { Sha256 = n.Note.Sha256, Version = n.Note.Version, Hash = n.Note.Hash, FileName = n.Note.FileName })
                .ToList(),
        };
}
