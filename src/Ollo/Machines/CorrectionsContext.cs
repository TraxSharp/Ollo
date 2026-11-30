using System.ComponentModel.DataAnnotations;

namespace Ollo.Machines;

/// <summary>Every correction rule, applied in order.</summary>
public sealed record CorrectionsContext
{
    [MaxLength(CorrectionsMachine.MostRules)]
    public CorrectionRule[] Rules { get; init; } = [];

    /// <summary>Suggested corrections you dismissed, by the words as heard, so they are not suggested again. Absent before suggestions.</summary>
    [MaxLength(CorrectionsMachine.MostDismissed)]
    public string[]? Dismissed { get; init; }
}
