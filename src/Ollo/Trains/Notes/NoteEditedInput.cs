namespace Ollo.Trains.Notes;

public sealed record NoteEditedInput
{
    public required string Sha256 { get; init; }

    /// <summary>SHA-256 of the edited note the Mac copied into <c>notes-in/&lt;sha256&gt;</c>.</summary>
    public required string Hash { get; init; }
}
