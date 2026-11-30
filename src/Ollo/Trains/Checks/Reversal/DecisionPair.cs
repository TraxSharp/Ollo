namespace Ollo.Trains.Checks.Reversal;

/// <summary>What the decision model reads to compare two decisions of one project.</summary>
public sealed record DecisionPair
{
    public required string Earlier { get; init; }

    public required string EarlierOn { get; init; }

    public required string Today { get; init; }
}
