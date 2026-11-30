namespace Ollo.Trains.Live;

public sealed record StartLiveInput
{
    /// <summary>The page's recording id (a GUID).</summary>
    public required string Id { get; init; }
}
