namespace Ollo.Catalog;

public sealed record ProjectView
{
    public required string Key { get; init; }

    public required string Name { get; init; }

    public required bool Archived { get; init; }
}
