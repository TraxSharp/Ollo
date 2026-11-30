namespace Ollo.Trains.Commands.Announce;

public sealed record AnnounceMeetingInput
{
    /// <summary>The recording's file name on the Mac, for the note's title. Never used as a path.</summary>
    public required string FileName { get; init; }

    public required long SizeBytes { get; init; }

    /// <summary>SHA-256 of the file, lowercase hex. The meeting's identity and the name it is copied in under.</summary>
    public required string Sha256 { get; init; }

    /// <summary>When the recording started, if the sender knows (the file's birth time, or the page's clock).</summary>
    public DateTimeOffset? RecordedAt { get; init; }
}
