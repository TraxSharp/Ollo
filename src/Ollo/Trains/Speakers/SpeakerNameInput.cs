namespace Ollo.Trains.Speakers;

public sealed record SpeakerNameInput
{
    /// <summary>The label in the transcript: "You", "Speaker 1"…</summary>
    public required string Label { get; init; }

    public required string Name { get; init; }
}
