namespace Ollo.Trains.Summarize;

/// <summary>The transcript cut into parts that each fit one call, and what the model is told about the meeting.</summary>
public sealed record TranscriptForModel(string Sha256, string About, IReadOnlyList<string> Parts);
