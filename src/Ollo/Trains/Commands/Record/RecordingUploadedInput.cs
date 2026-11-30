namespace Ollo.Trains.Commands.Record;

public sealed record RecordingUploadedInput
{
    public required string Sha256 { get; init; }
}
