namespace Ollo.Trains.Restore;

public sealed record RestoreMeetingInput
{
    public required string Sha256 { get; init; }

    /// <summary>Whether the note had a summary, so a summary file is expected too.</summary>
    public bool Summary { get; init; }
}
