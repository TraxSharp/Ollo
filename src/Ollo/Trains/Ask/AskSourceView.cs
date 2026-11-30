namespace Ollo.Trains.Ask;

/// <summary>A meeting the answer draws on.</summary>
public sealed record AskSourceView
{
    public required string Sha256 { get; init; }

    public required string Title { get; init; }
}
