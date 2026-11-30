namespace Ollo.Trains.Commands.Retry;

public sealed record RetryMeetingInput
{
    public required string Sha256 { get; init; }
}
