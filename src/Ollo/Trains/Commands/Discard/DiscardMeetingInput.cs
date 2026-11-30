namespace Ollo.Trains.Commands.Discard;

public sealed record DiscardMeetingInput
{
    public required string Sha256 { get; init; }
}
