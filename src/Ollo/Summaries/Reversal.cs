namespace Ollo.Summaries;

/// <summary>A decision in this meeting that changes one made in an earlier meeting of the same project.</summary>
public sealed record Reversal
{
    public required string Decision { get; init; }

    public required string EarlierSha256 { get; init; }

    public required string EarlierTitle { get; init; }

    public required DateTimeOffset EarlierDate { get; init; }

    public required string Earlier { get; init; }

    public required double Probability { get; init; }
}
