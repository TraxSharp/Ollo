using Ollo.Machines;
using Ollo.Summaries;

namespace Ollo.Trains.Summarize;

/// <summary>
/// The transcript cut into parts that each fit one call, what the model is told about the meeting, and the numbered
/// turns the parts are made of (what the notes cite), and the meeting's type (the sections it adds).
/// </summary>
public sealed record TranscriptForModel(string Sha256, string About, IReadOnlyList<string> Parts, IReadOnlyList<Turn> Turns, MeetingType Type);
