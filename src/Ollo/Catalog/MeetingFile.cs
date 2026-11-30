namespace Ollo.Catalog;

/// <summary>What an upload is checked against: the meeting's state, and the size it was announced with.</summary>
public sealed record MeetingFile(string State, long SizeBytes);
