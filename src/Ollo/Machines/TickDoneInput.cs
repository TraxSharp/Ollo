namespace Ollo.Machines;

/// <summary>What <see cref="EntryTrigger.TickDone"/> carries: one action item, by its text, ticked or not.</summary>
public sealed record TickDoneInput
{
    public string Task { get; init; } = "";

    public bool Done { get; init; }
}
