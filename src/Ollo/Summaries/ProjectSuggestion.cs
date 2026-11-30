namespace Ollo.Summaries;

/// <summary>A project a meeting filed under none probably belongs in, and how sure the decision model was.</summary>
public sealed record ProjectSuggestion
{
    public required string Key { get; init; }

    public required string Name { get; init; }

    public required double Probability { get; init; }
}
