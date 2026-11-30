namespace Ollo.Trains.Notes;

public sealed record PendingNotesView
{
    public required IReadOnlyList<PendingNoteView> Notes { get; init; }
}
