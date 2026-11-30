namespace Ollo.Machines;

/// <summary>What <see cref="MeetingTrigger.Arrived"/> carries: the hash the app computed of the file in intake.</summary>
public sealed record ArrivedInput
{
    public string Sha256 { get; init; } = "";
}
