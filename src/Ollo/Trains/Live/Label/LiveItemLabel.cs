namespace Ollo.Trains.Live.Label;

/// <summary>
/// Your verdict on one item of the live agenda, as labelled data for tuning its bar: which run's decision made it (its
/// <c>trax.metadata</c> id, whose <c>trax.decision</c> rows hold the question and the answer), what kind of item it is,
/// and whether you kept or dismissed it. No words of the meeting.
/// </summary>
public sealed record LiveItemLabel
{
    /// <summary>The run whose decision made the item.</summary>
    public required long Run { get; init; }

    /// <summary>question, brief, action, decision, section, recall or reversal.</summary>
    public required string Kind { get; init; }

    /// <summary>The item's status when you judged it (Answered, Done, You…), which the decision gave it.</summary>
    public required string Status { get; init; }

    public required bool Keep { get; init; }
}
