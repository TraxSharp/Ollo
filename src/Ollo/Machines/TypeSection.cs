using System.ComponentModel.DataAnnotations;

namespace Ollo.Machines;

/// <summary>One extra section a meeting type adds to the summary: its heading, and what the model is told to put there.</summary>
public sealed record TypeSection
{
    [MaxLength(MeetingTypesMachine.LongestName)]
    public string Name { get; init; } = "";

    [MaxLength(MeetingTypesMachine.LongestInstruction)]
    public string Instruction { get; init; } = "";
}
