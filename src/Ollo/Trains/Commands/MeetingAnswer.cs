namespace Ollo.Trains.Commands;

/// <summary>Where the meeting is after a command, or the typed reason it refused.</summary>
public sealed record MeetingAnswer
{
    /// <summary>The meeting's state after the command; null when it was refused before reaching a meeting.</summary>
    public string? State { get; init; }

    /// <summary>
    /// Null when the command was applied. Otherwise the machine's code (<c>NO_TRANSITION</c>, <c>GUARD_FAILED</c>,
    /// <c>NOT_FOUND</c>, <c>CONFLICT</c>…) or this app's own (<c>DUPLICATE</c>, <c>BAD_HASH</c>, <c>NOT_IN_INTAKE</c>,
    /// <c>HASH_MISMATCH</c>, <c>BAD_NAME</c>).
    /// </summary>
    public string? Problem { get; init; }

    public static MeetingAnswer Refused(string problem, string? state = null) =>
        new() { Problem = problem, State = state };
}
