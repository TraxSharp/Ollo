using Ollo.Machines;

namespace Ollo.Trains.Corrections;

public sealed record CorrectionsView
{
    public required IReadOnlyList<CorrectionRule> Rules { get; init; }

    /// <summary>Corrections the summaries suggested that are neither a rule yet nor dismissed, newest meeting first.</summary>
    public IReadOnlyList<SuggestionView> Suggestions { get; init; } = [];

    /// <summary>Suggestions you dismissed (the words as heard); sent back with the rules to keep them.</summary>
    public IReadOnlyList<string> Dismissed { get; init; } = [];
}
