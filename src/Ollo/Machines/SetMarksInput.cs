namespace Ollo.Machines;

/// <summary>What <see cref="EntryTrigger.SetMarks"/> carries: every note at a moment, replacing the ones before.</summary>
public sealed record SetMarksInput
{
    public Mark[] Marks { get; init; } = [];
}
