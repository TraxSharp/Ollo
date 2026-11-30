namespace Ollo.Trains.Transcribe;

/// <summary>Every chunk, in order, with its words.</summary>
public sealed record TranscribedLines(MeetingWav Wav, IReadOnlyList<TranscriptLine> Lines);
