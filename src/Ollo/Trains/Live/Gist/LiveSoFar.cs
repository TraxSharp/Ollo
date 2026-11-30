namespace Ollo.Trains.Live.Gist;

/// <summary>The live transcript so far, for a short summary while the meeting is still going.</summary>
public sealed record LiveSoFar
{
    public required string Lines { get; init; }
}
