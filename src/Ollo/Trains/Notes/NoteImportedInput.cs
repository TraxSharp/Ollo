namespace Ollo.Trains.Notes;

public sealed record NoteImportedInput
{
    /// <summary>The meeting's hash, from the note's <c>meeting</c> property.</summary>
    public required string Sha256 { get; init; }

    /// <summary>SHA-256 of the note the Mac copied into <c>notes-in/&lt;sha256&gt;</c>.</summary>
    public required string Hash { get; init; }
}
