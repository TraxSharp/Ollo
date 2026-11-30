namespace Ollo.Trains.Corrections;

/// <summary>A correction a summary suggested, not yet added or dismissed, and the meeting it came from.</summary>
public sealed record SuggestionView
{
    public required string Heard { get; init; }

    public required string Meant { get; init; }

    public required string Line { get; init; }

    public required string Sha256 { get; init; }

    public required string Title { get; init; }
}
