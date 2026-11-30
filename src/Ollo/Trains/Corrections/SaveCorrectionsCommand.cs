namespace Ollo.Trains.Corrections;

/// <summary>Every correction rule, replacing the ones before.</summary>
public sealed record SaveCorrectionsCommand
{
    public required IReadOnlyList<CorrectionRuleInput> Rules { get; init; }
}
