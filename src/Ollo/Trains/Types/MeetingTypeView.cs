using Ollo.Machines;

namespace Ollo.Trains.Types;

/// <summary>A meeting type, as the page lists it.</summary>
public sealed record MeetingTypeView
{
    public required string Key { get; init; }

    public required string Name { get; init; }

    /// <summary>One every copy of Ollo has; you can't change or delete it.</summary>
    public required bool BuiltIn { get; init; }

    public required IReadOnlyList<TypeSection> Sections { get; init; }
}
