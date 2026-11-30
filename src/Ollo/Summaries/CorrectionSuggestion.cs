namespace Ollo.Summaries;

/// <summary>A correction rule the summarizer proposed and the decision model agreed with, for you to accept or dismiss.</summary>
public sealed record CorrectionSuggestion
{
    public required string Heard { get; init; }

    public required string Meant { get; init; }

    /// <summary>The transcript line it was heard in.</summary>
    public required string Line { get; init; }

    public double? At { get; init; }

    public required double Probability { get; init; }
}
