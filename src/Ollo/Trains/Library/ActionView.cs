namespace Ollo.Trains.Library;

public sealed record ActionView
{
    public required string Owner { get; init; }

    public required string Task { get; init; }

    public required bool Done { get; init; }
}
