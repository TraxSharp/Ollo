namespace Ollo.Trains.Commands.Record;

public sealed record StartRecordingInput
{
    /// <summary>The name the page gives the recording ("Recording 2026-11-29 14.05.ogg"), for the title until one is set.</summary>
    public required string FileName { get; init; }

    public required long SizeBytes { get; init; }

    /// <summary>SHA-256 of the recording, lowercase hex, computed in the browser. The app checks it on arrival.</summary>
    public required string Sha256 { get; init; }

    /// <summary>When Record was pressed.</summary>
    public required DateTimeOffset RecordedAt { get; init; }
}
