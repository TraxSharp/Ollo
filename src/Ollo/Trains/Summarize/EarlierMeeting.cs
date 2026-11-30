using Ollo.Summaries;

namespace Ollo.Trains.Summarize;

/// <summary>An earlier summarized meeting of the same project, with its notes (corrections applied) and ticked items.</summary>
public sealed record EarlierMeeting(string Sha256, string Title, DateTimeOffset Date, MeetingNotes Notes, IReadOnlySet<string> Done);
