namespace Ollo.Trains.Transcribe;

/// <summary>
/// The recording as 16 kHz mono WAV, the only format the speech models take, and for a page recording its two
/// channels apart (<see cref="Channels"/>), to tell the user from the call.
/// </summary>
public sealed record MeetingWav(string Sha256, string Path, double Seconds, ChannelPcm? Channels = null);
