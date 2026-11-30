using Ollo.Machines;

namespace Ollo.Trains.Corrections;

public sealed record CorrectionsView
{
    public required IReadOnlyList<CorrectionRule> Rules { get; init; }
}
