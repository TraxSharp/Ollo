namespace Ollo.Machines;

/// <summary>
/// What <see cref="EntryTrigger.AutoTag"/> carries: the summary's topic tags. The ones never suggested before are added
/// to the entry's tags as they are then, and recorded so they are never added again.
/// </summary>
public sealed record AutoTagInput
{
    public string[] Suggested { get; init; } = [];
}
