namespace Ollo.Trains.Marks;

/// <summary>
/// A meeting's notes at moments. With <see cref="Merge"/>, they are added to the ones it has (one already there is not
/// added twice), as the recorder does when it sends the notes made while recording; without, they replace them all.
/// </summary>
public sealed record SaveMarksCommand
{
    public required string Sha256 { get; init; }

    public required IReadOnlyList<MarkInput> Marks { get; init; }

    public bool? Merge { get; init; }
}
