namespace Ollo.Trains.Transcribe;

/// <summary>The intake file, whose hash was checked against the meeting's.</summary>
public sealed record VerifiedAudio(string Sha256, string Path, bool YouOnLeft);
