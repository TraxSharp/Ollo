namespace Ollo.Catalog;

public sealed record ProjectView
{
    public required string Key { get; init; }

    public required string Name { get; init; }

    /// <summary>The meeting type its meetings get unless one says otherwise (its key); null: General.</summary>
    public string? MeetingType { get; init; }

    public required bool Archived { get; init; }
}
