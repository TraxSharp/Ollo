namespace Ollo.Trains.Library;

public sealed record NotesView
{
    public required IReadOnlyList<MeetingNotesView> Meetings { get; init; }
}
