namespace Ollo.Trains.Health;

public sealed record HealthOutput
{
    public required string Model { get; init; }

    /// <summary>The meeting this run started summarizing, if any.</summary>
    public string? Summarizing { get; init; }

    /// <summary>Why this run started nothing, when it did not (shown on the run in the console).</summary>
    public string? Note { get; init; }
}
