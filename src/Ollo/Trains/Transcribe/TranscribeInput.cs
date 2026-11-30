namespace Ollo.Trains.Transcribe;

/// <summary>The meeting to transcribe, by the hash its intake file is named after.</summary>
public sealed record TranscribeInput
{
    public required string Sha256 { get; init; }

    /// <summary>The recording is the page's two-channel kind: you on the left, the call on the right.</summary>
    public bool YouOnLeft { get; init; }
}
