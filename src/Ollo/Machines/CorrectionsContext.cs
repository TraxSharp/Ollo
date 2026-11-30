using System.ComponentModel.DataAnnotations;

namespace Ollo.Machines;

/// <summary>Every correction rule, applied in order.</summary>
public sealed record CorrectionsContext
{
    [MaxLength(CorrectionsMachine.MostRules)]
    public CorrectionRule[] Rules { get; init; } = [];
}
