using Ollo.Catalog;
using Ollo.Machines;
using Trax.Core.Junction;

namespace Ollo.Trains.Notes.Junctions;

public class ListWithdrawnNotes(MeetingCatalog catalog) : Junction<WithdrawnNotesInput, WithdrawnNotesView>
{
    public override async Task<WithdrawnNotesView> Run(WithdrawnNotesInput input) =>
        new()
        {
            Notes = (await catalog.Notes(CancellationToken).ConfigureAwait(false))
                .Where(n => string.Equals(n.State, nameof(NoteState.Withdrawn), StringComparison.Ordinal))
                .Select(n => new WithdrawnNoteView { Sha256 = n.Note.Sha256 })
                .ToList(),
        };
}
