using Ollo.Catalog;
using Ollo.Summaries;
using Ollo.Trains.Transcribe;

namespace Ollo.Obsidian;

/// <summary>Everything a meeting's note is written from.</summary>
public sealed record NoteSource(
    TimelineMeeting Meeting,
    string? ProjectName,
    MeetingSummary? Summary,
    IReadOnlyList<TranscriptLine> Lines
);
