namespace Ollo.Trains.Corrections;

public sealed record CorrectionRuleInput
{
    /// <summary>What the transcript says ("K 8 S").</summary>
    public required string From { get; init; }

    /// <summary>What it should say ("Kubernetes").</summary>
    public required string To { get; init; }
}
