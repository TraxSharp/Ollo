namespace Ollo.Trains.Live.Questions;

/// <summary>What the decision model reads to follow a question raised earlier in a live meeting.</summary>
public sealed record OpenQuestion
{
    /// <summary>The lines the question was raised in.</summary>
    public required string Raised { get; init; }

    /// <summary>The newest lines, which the question is about.</summary>
    public required string NewestLines { get; init; }
}
