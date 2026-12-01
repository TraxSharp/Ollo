namespace Ollo.Machines;

/// <summary>What <see cref="EntryTrigger.AddMarks"/> carries: notes at moments, added to the ones there.</summary>
public sealed record AddMarksInput
{
    public Mark[] Marks { get; init; } = [];
}
