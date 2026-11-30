namespace Ollo.Trains.Speakers;

/// <summary>Every name for a meeting's speakers: a label left out, or given an empty name, keeps its label.</summary>
public sealed record NameSpeakersCommand
{
    public required string Sha256 { get; init; }

    public required IReadOnlyList<SpeakerNameInput> Names { get; init; }
}
