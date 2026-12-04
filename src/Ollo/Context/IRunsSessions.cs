namespace Ollo.Context;

/// <summary>A source whose items have live working sessions a meeting may join (a context server with <c>sessions</c>).</summary>
public interface IRunsSessions
{
    /// <summary>The live sessions on an item; none without the feature.</summary>
    Task<IReadOnlyList<WorkSession>> Sessions(ContextRef target, CancellationToken ct);

    /// <summary>One session with its targets.</summary>
    Task<WorkSession> Session(string id, CancellationToken ct);

    /// <summary>Joins as the meeting; answers the participant id to send with each contribution.</summary>
    Task<string> Join(string id, string meeting, DateOnly date, CancellationToken ct);

    Task Leave(string id, string participant, CancellationToken ct);

    /// <summary>Sends what the person confirmed; answers the link to it, if the server gives one.</summary>
    Task<string?> Contribute(string id, SessionContribution contribution, CancellationToken ct);
}
