namespace Ollo.Trains.Corrections;

/// <summary>Every correction rule, replacing the ones before.</summary>
public sealed record SaveCorrectionsCommand
{
    public required IReadOnlyList<CorrectionRuleInput> Rules { get; init; }

    /// <summary>Suggested corrections you dismissed (the words as heard). Null keeps the ones already dismissed.</summary>
    public IReadOnlyList<string>? Dismissed { get; init; }
}
