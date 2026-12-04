namespace Ollo.Live.Agenda;

/// <summary>What the meeting was known to be about before anyone spoke: its calendar event, and what waits on you about its repositories.</summary>
internal sealed record MeetingBefore(MeetingEvent? Event, IReadOnlyList<PreparedItem> Waiting)
{
    public static readonly MeetingBefore None = new(Event: null, Waiting: []);
}
