namespace Ollo.Catalog;

/// <summary>
/// What an upload is checked against: the meeting's state, and the size it was announced with (and its name). And how
/// long the recording is, once transcribed, which a note at a moment is checked against.
/// </summary>
public sealed record MeetingFile(string State, long SizeBytes, string FileName = "", double? AudioSeconds = null);
