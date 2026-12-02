namespace Ollo.Trains.Types;

public sealed record MeetingTypeInput
{
    /// <summary>The type's key, to keep it; null (or a key not yours) makes a new type.</summary>
    public string? Key { get; init; }

    public required string Name { get; init; }

    public required IReadOnlyList<TypeSectionInput> Sections { get; init; }
}
