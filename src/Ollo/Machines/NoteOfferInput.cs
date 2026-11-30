namespace Ollo.Machines;

/// <summary>What <see cref="NoteTrigger.Offer"/> carries: the new version.</summary>
public sealed record NoteOfferInput
{
    public int Version { get; init; }

    public string Hash { get; init; } = "";

    public string FileName { get; init; } = "";
}
