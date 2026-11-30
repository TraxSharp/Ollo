namespace Ollo.Trains.Library;

public sealed record SearchInput
{
    /// <summary>At least two characters; matched case-insensitively.</summary>
    public required string Text { get; init; }
}
