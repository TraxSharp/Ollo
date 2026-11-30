namespace Ollo.Trains.Live.Tag;

/// <summary>What the decision model reads live: the newest lines, and a few before them for context.</summary>
public sealed record LiveWindow
{
    public required string Before { get; init; }

    /// <summary>The last lines, which the questions are about.</summary>
    public required string LastLines { get; init; }
}
