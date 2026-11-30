namespace Ollo.Summaries;

/// <summary>An open action item from an earlier meeting in the same project, and what this meeting said about it.</summary>
public sealed record FollowUp
{
    public required string FromSha256 { get; init; }

    public required string FromTitle { get; init; }

    public required DateTimeOffset FromDate { get; init; }

    public required string Owner { get; init; }

    public required string Task { get; init; }

    /// <summary><c>Done</c>, <c>Progressed</c> or <c>Blocked</c> (an item the meeting did not mention is left out).</summary>
    public required string Status { get; init; }

    public required double Confidence { get; init; }

    /// <summary>Seconds into this meeting where it came up, when known.</summary>
    public double? At { get; init; }

    /// <summary>Ticked done in the earlier meeting because of this one.</summary>
    public bool Closed { get; init; }
}
