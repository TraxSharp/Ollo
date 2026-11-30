namespace Ollo.Trains.Transcribe;

/// <summary>Who spoke when, as the diarizer found it.</summary>
public sealed record SpeakerTurns(MeetingWav Wav, IReadOnlyList<SpeakerTurn> Turns);
