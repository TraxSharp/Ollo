namespace Ollo.Live;

/// <summary>A stretch of speech the voice detector found on one side, waiting to be decoded.</summary>
internal sealed record LiveSpeech(LiveSession Session, string Speaker, double Start, float[] Samples);
