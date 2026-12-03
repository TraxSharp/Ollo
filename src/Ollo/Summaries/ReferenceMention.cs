namespace Ollo.Summaries;

/// <summary>One turn that named an issue or pull request, with the lines around it as the summarizer read them.</summary>
public sealed record ReferenceMention
{
    /// <summary>The numbered turn (as the notes' evidence cites turns).</summary>
    public required int Turn { get; init; }

    /// <summary>Seconds into the recording of that turn.</summary>
    public required double At { get; init; }

    /// <summary>The words it was found in, as the spotter read them ("pr 238 in widgetshop").</summary>
    public required string Said { get; init; }

    /// <summary>The turn before, the turn, and the turn after, as <c>#12 [3:04] Dana: words</c>, each cut around the mention.</summary>
    public required IReadOnlyList<string> Lines { get; init; }
}
