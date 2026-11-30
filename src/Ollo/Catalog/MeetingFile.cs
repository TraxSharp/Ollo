namespace Ollo.Catalog;

/// <summary>What an upload is checked against: the meeting's state, and the size it was announced with (and its name).</summary>
public sealed record MeetingFile(string State, long SizeBytes, string FileName = "");
