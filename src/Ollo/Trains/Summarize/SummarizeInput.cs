namespace Ollo.Trains.Summarize;

public sealed record SummarizeInput
{
    public required string Sha256 { get; init; }

    /// <summary>The recording's name, for the model when the meeting has no title.</summary>
    public string FileName { get; init; } = "";
}
