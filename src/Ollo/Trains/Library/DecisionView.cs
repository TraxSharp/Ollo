namespace Ollo.Trains.Library;

/// <summary>A decision with where it was made and whether the transcript clearly backs it up.</summary>
public sealed record DecisionView
{
    public required string Text { get; init; }

    /// <summary>Seconds into the recording where it was made, when the summary cites it.</summary>
    public double? At { get; init; }

    /// <summary>Not clearly in the transcript: shown apart, as "maybe".</summary>
    public required bool Maybe { get; init; }
}
