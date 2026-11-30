namespace Ollo.Trains.Transcribe;

/// <summary>One chunk of one turn, and the words in it (empty when the model heard none).</summary>
public sealed record TranscriptLine(double Start, double End, string Speaker, string Text);
