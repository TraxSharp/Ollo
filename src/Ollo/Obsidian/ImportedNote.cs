using Ollo.Machines;
using Ollo.Summaries;
using Ollo.Trains.Transcribe;

namespace Ollo.Obsidian;

/// <summary>A meeting as its Obsidian note has it, read back whole by <see cref="NoteImport"/>.</summary>
public sealed record ImportedNote
{
    public required string Sha256 { get; init; }

    /// <summary>The title, date, project, tags, My notes and ticked action items, as an edit reads them.</summary>
    public required NoteEdit Edit { get; init; }

    /// <summary>The summary's notes; null when the note has no summary yet (the meeting is summarized again).</summary>
    public MeetingNotes? Notes { get; init; }

    /// <summary>One line per turn: the note keeps when each turn started, not each word.</summary>
    public required IReadOnlyList<TranscriptLine> Lines { get; init; }

    /// <summary>Your notes at moments, from the transcript's callouts.</summary>
    public required IReadOnlyList<Mark> Marks { get; init; }

    public double? AudioSeconds { get; init; }

    public bool Archived { get; init; }
}
