namespace Ollo.Live.Agenda;

/// <summary>
/// The calendar event a recording is of, as the page sends it for the meeting so far: its title and the attendees'
/// names (never their addresses). Kept in memory with the live session only.
/// </summary>
public sealed record MeetingEvent(string Title, IReadOnlyList<string> Attendees)
{
    /// <summary>The longest title taken.</summary>
    public const int LongestTitle = 120;

    /// <summary>The longest attendee name taken.</summary>
    public const int LongestName = 60;

    /// <summary>The most attendees taken.</summary>
    public const int MostAttendees = 50;
}
