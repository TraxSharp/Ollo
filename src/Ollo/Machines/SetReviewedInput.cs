namespace Ollo.Machines;

/// <summary>What <see cref="EntryTrigger.SetReviewed"/> carries: every item reviewed so far.</summary>
public sealed record SetReviewedInput
{
    public ReviewedItem[] Reviewed { get; init; } = [];
}
