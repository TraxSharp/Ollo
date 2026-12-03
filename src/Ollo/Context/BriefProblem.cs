namespace Ollo.Context;

/// <summary>A source whose brief couldn't be read: its items are missing, not gone.</summary>
public sealed record BriefProblem(string Source, string SourceName, string Problem);
