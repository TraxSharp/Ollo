namespace Ollo.Trains.Live.Gist;

/// <summary>Up to three short lines: what the meeting has covered and settled so far.</summary>
public sealed record LiveGist
{
    public string Gist { get; init; } = "";
}
