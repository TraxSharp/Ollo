namespace Ollo.Trains.Notes;

public sealed record WithdrawnNotesView
{
    public required IReadOnlyList<WithdrawnNoteView> Notes { get; init; }
}
