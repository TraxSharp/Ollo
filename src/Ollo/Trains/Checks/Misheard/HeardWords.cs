namespace Ollo.Trains.Checks.Misheard;

/// <summary>What the decision model reads to check a proposed correction: the line, the words as heard, and the suggestion.</summary>
public sealed record HeardWords
{
    public required string Line { get; init; }

    public required string Heard { get; init; }

    public required string Suggested { get; init; }
}
