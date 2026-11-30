namespace Ollo.Machines;

/// <summary>What <see cref="EntryTrigger.NameSpeakers"/> carries: every speaker's name, replacing the ones before.</summary>
public sealed record NameSpeakersInput
{
    public SpeakerName[] Names { get; init; } = [];
}
