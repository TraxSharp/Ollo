namespace Ollo.Machines;

/// <summary>What <see cref="MeetingTypesTrigger.Set"/> carries: every one of your types, replacing the ones before.</summary>
public sealed record SetMeetingTypesInput
{
    public MeetingType[] Types { get; init; } = [];
}
