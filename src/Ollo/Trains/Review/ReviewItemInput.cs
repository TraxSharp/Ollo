namespace Ollo.Trains.Review;

public sealed record ReviewItemInput
{
    public required string Sha256 { get; init; }

    /// <summary>"question", "decision" or "action".</summary>
    public required string Kind { get; init; }

    /// <summary>The item's text, as the summary shows it.</summary>
    public required string Text { get; init; }

    /// <summary>True keeps it, false dismisses it, null forgets the choice (it is to be reviewed again).</summary>
    public bool? Keep { get; init; }
}
