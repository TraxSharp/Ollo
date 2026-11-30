namespace Ollo.Trains.Checks.FollowUp;

/// <summary>What the decision model reads to follow up an earlier action item: the item, and where today's meeting may mention it.</summary>
public sealed record OpenItem
{
    /// <summary>"Owner: task".</summary>
    public required string Item { get; init; }

    /// <summary>When it was agreed, as a date.</summary>
    public required string AgreedOn { get; init; }

    /// <summary>The turns of today's meeting most like the item.</summary>
    public required string Excerpt { get; init; }
}
