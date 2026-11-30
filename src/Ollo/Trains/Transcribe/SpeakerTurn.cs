namespace Ollo.Trains.Transcribe;

/// <summary>One stretch of one speaker, in seconds from the start.</summary>
public sealed record SpeakerTurn(double Start, double End, string Speaker);
