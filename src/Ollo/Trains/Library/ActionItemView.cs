namespace Ollo.Trains.Library;

public sealed record ActionItemView
{
    public required string Owner { get; init; }

    public required string Task { get; init; }

    /// <summary>Seconds into the recording where it was agreed, when the summary cites it.</summary>
    public double? At { get; init; }

    /// <summary>Not clearly in the transcript: shown apart, as "maybe".</summary>
    public bool Maybe { get; init; }
}
