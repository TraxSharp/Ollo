namespace Ollo.Trains.Notes;

public sealed record NoteFetchedInput
{
    public required string Sha256 { get; init; }

    /// <summary>The version the Mac copied; refused as <c>STALE</c> when a newer one was offered since.</summary>
    public required int Version { get; init; }
}
