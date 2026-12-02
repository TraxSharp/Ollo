namespace Ollo.Trains.Live.CatchUp;

/// <summary>The stretch of a live transcript someone missed, for a recap on request.</summary>
public sealed record CatchUpAsk
{
    public required string Lines { get; init; }
}
