using Ollo.Summaries;

namespace Ollo.Trains.Summarize;

/// <summary>The model's notes for the whole meeting, before they are checked and written.</summary>
public sealed record SummaryDraft(string Sha256, MeetingNotes Notes, int Parts, IReadOnlyList<Turn> Turns);
