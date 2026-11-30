namespace Ollo.Machines;

/// <summary>What <see cref="EntryTrigger.SetDone"/> carries: every ticked action item, by its text.</summary>
public sealed record SetDoneInput
{
    public string[] Done { get; init; } = [];
}
