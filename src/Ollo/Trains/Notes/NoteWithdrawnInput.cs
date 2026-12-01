namespace Ollo.Trains.Notes;

public sealed record NoteWithdrawnInput
{
    /// <summary>The discarded meeting whose note the Mac deleted from the vault.</summary>
    public required string Sha256 { get; init; }
}
