namespace Ollo.Trains.Notes;

/// <summary>A discarded meeting's note: delete the vault's copy (the note whose <c>meeting</c> property is <see cref="Sha256"/>).</summary>
public sealed record WithdrawnNoteView
{
    public required string Sha256 { get; init; }
}
