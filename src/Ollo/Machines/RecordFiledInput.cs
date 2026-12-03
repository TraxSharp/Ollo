namespace Ollo.Machines;

/// <summary>What <see cref="EntryTrigger.RecordFiled"/> carries: one item filed out of the meeting, and where it went.</summary>
public sealed record RecordFiledInput
{
    public FiledItem Filed { get; init; } = new();
}
