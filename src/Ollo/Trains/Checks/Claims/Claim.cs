namespace Ollo.Trains.Checks.Claims;

/// <summary>What the decision model reads to check one item of the notes: the item and the turns it cites.</summary>
public sealed record Claim
{
    /// <summary><c>decision</c> or <c>action item</c>.</summary>
    public required string Kind { get; init; }

    public required string Item { get; init; }

    /// <summary>The cited turns (and the one before each), as the summarizer read them.</summary>
    public required string Excerpt { get; init; }
}
