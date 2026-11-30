namespace Ollo.Trains.Library;

public sealed record ActionItemView
{
    public required string Owner { get; init; }

    public required string Task { get; init; }
}
