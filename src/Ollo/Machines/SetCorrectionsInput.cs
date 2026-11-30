namespace Ollo.Machines;

/// <summary>What <see cref="CorrectionsTrigger.Set"/> carries: every rule, replacing the ones before.</summary>
public sealed record SetCorrectionsInput
{
    public CorrectionRule[] Rules { get; init; } = [];
}
