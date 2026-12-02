namespace Ollo.Trains.Types;

public sealed record TypeSectionInput
{
    /// <summary>The section's heading ("Blockers").</summary>
    public required string Name { get; init; }

    /// <summary>What the model puts there, in a few words ("what blocks each person").</summary>
    public string? Instruction { get; init; }
}
