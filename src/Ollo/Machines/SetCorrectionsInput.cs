namespace Ollo.Machines;

/// <summary>What <see cref="CorrectionsTrigger.Set"/> carries: every rule and every dismissed suggestion, replacing the ones before.</summary>
public sealed record SetCorrectionsInput
{
    public CorrectionRule[] Rules { get; init; } = [];

    public string[] Dismissed { get; init; } = [];
}
