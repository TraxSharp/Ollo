namespace Ollo.Trains.Types;

public sealed record SetMeetingTypeCommand
{
    public required string Sha256 { get; init; }

    /// <summary>The type's key; null or empty follows the meeting's project.</summary>
    public string? Type { get; init; }
}
