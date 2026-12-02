namespace Ollo.Trains.Types;

public sealed record MeetingTypesView
{
    /// <summary>The built-in types (General first), then yours.</summary>
    public required IReadOnlyList<MeetingTypeView> Types { get; init; }
}
