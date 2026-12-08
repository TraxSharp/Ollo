namespace Ollo.Tests.ContextServers.Contract.Models;

public record ContributionResult
{
    /// <summary>SENT, STALE (the target closed or changed: Ollo shows the session as it is now), or REFUSED (see problem).</summary>
    public required global::Ollo.Tests.ContextServers.Contract.Models.SendOutcome Outcome { get; init; }

    public string? Id { get; init; }

    public string? Url { get; init; }

    /// <summary>The session after this contribution, so Ollo needs no second read.</summary>
    public global::Ollo.Tests.ContextServers.Contract.Models.Session? Session { get; init; }

    public global::Ollo.Tests.ContextServers.Contract.Models.Problem? Problem { get; init; }
}
