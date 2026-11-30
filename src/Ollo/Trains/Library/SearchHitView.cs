namespace Ollo.Trains.Library;

/// <summary>One match: in which meeting, where (title, notes, summary, decision, action, transcript), and the line it is in.</summary>
public sealed record SearchHitView
{
    public required string Sha256 { get; init; }

    public required string Where { get; init; }

    /// <summary>For a transcript match: seconds from the start, and who said it.</summary>
    public double? Start { get; init; }

    public string? Speaker { get; init; }

    public required string Snippet { get; init; }
}
