namespace Ollo.Trains.Ask;

public sealed record AskInput
{
    /// <summary>A question about your meetings, in your own words.</summary>
    public required string Question { get; init; }

    /// <summary>Optional: only this project's meetings.</summary>
    public string? ProjectKey { get; init; }
}
