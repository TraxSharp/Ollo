using System.ComponentModel.DataAnnotations;

namespace Ollo.Machines;

/// <summary>A word or phrase speech recognition gets wrong ("K 8 S"), and what it should say ("Kubernetes").</summary>
public sealed record CorrectionRule
{
    [MaxLength(CorrectionsMachine.LongestPhrase)]
    public string From { get; init; } = "";

    [MaxLength(CorrectionsMachine.LongestPhrase)]
    public string To { get; init; } = "";
}
