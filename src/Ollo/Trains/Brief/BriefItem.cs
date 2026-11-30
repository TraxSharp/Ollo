namespace Ollo.Trains.Brief;

/// <summary>An open action item or a recent decision, and the meeting it is from.</summary>
public sealed record BriefItem
{
    public required string Sha256 { get; init; }

    public required string Title { get; init; }

    public required DateTimeOffset Date { get; init; }

    /// <summary>Who owns an action item; null for a decision.</summary>
    public string? Owner { get; init; }

    public required string Text { get; init; }
}
