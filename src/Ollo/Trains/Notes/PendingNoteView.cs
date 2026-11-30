namespace Ollo.Trains.Notes;

/// <summary>A note offered and not yet fetched: copy <c>notes/&lt;sha256&gt;.md</c>, check its hash, name it <see cref="FileName"/>.</summary>
public sealed record PendingNoteView
{
    public required string Sha256 { get; init; }

    public required int Version { get; init; }

    public required string Hash { get; init; }

    public required string FileName { get; init; }
}
