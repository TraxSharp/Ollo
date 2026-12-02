namespace Ollo.Trains.Types;

/// <summary>Every one of your meeting types, replacing the ones before: one left out is deleted.</summary>
public sealed record SaveMeetingTypesCommand
{
    public required IReadOnlyList<MeetingTypeInput> Types { get; init; }
}
