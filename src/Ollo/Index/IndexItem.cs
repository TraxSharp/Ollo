namespace Ollo.Index;

/// <summary>One searchable piece of a meeting: a stretch of the transcript, a decision, or an action item.</summary>
public sealed record IndexItem
{
    /// <summary><c>turns</c>, <c>decision</c> or <c>action</c>.</summary>
    public required string Kind { get; init; }

    /// <summary>The text that was embedded (a stretch of turns as the model reads them, or the item).</summary>
    public required string Text { get; init; }

    /// <summary>Seconds into the recording where it starts, when known.</summary>
    public double? At { get; init; }

    public required float[] Vector { get; init; }
}
