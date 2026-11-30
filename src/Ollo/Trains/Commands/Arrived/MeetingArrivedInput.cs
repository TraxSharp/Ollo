namespace Ollo.Trains.Commands.Arrived;

public sealed record MeetingArrivedInput
{
    public required string Sha256 { get; init; }
}
