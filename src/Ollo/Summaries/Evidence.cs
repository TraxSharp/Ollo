namespace Ollo.Summaries;

/// <summary>
/// Where in the transcript a decision or action item comes from, and whether the decision model found it there.
/// Absent on summaries made before notes cited the transcript.
/// </summary>
public sealed record Evidence
{
    /// <summary>The numbered turns the summarizer cited.</summary>
    public IReadOnlyList<int> Turns { get; init; } = [];

    /// <summary>Seconds into the recording of the first cited turn.</summary>
    public double? At { get; init; }

    /// <summary>The decision model's probability that the cited turns back the item up; null when it was not asked.</summary>
    public double? Support { get; init; }

    /// <summary>The cited turns did not clearly back it up: the page and the note list it apart, as "maybe".</summary>
    public bool Maybe { get; init; }
}
