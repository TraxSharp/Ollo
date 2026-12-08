namespace Ollo.Tests.ContextServers.Contract.Models;

public record ContributeInput
{
    public required string IdempotencyKey { get; init; }

    public required string Session { get; init; }

    public required string Participant { get; init; }

    public required global::Ollo.Tests.ContextServers.Contract.Models.ContributionKind Kind { get; init; }

    /// <summary>Null: the session as a whole.</summary>
    public global::Ollo.Tests.ContextServers.Contract.Models.TargetRef? Target { get; init; }

    /// <summary>The person's own words, never the transcript.</summary>
    public string? Text { get; init; }

    /// <summary>For an ANSWER: one per part, in order.</summary>
    public global::System.Collections.Generic.IReadOnlyList<global::Ollo.Tests.ContextServers.Contract.Models.PartAnswer>? Answers { get; init; }
}
