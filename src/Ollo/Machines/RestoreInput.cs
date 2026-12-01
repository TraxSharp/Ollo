namespace Ollo.Machines;

/// <summary>What <see cref="MeetingTrigger.Restore"/> carries: the meeting's numbers and gist, from its note.</summary>
public sealed record RestoreInput
{
    public double? AudioSeconds { get; init; }

    public int? Speakers { get; init; }

    public int? Chunks { get; init; }

    public string? Gist { get; init; }
}
