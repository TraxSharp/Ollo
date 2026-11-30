namespace Ollo.Trains.Transcribe;

/// <summary>A two-channel recording's channels as raw 16 kHz mono 16-bit little-endian PCM: you, and the call.</summary>
public sealed record ChannelPcm(string Left, string Right);
