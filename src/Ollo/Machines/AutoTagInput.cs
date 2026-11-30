namespace Ollo.Machines;

/// <summary>What <see cref="EntryTrigger.AutoTag"/> carries: the entry's tags with the new ones added, and the record of them.</summary>
public sealed record AutoTagInput
{
    public string[] Tags { get; init; } = [];

    public string[] AutoTagged { get; init; } = [];
}
