namespace Ollo.Machines;

/// <summary>What <see cref="ProjectTrigger.SetKeepLocal"/> carries: whether the project's meetings stay off the cloud model.</summary>
public sealed record KeepLocalInput
{
    public bool? KeepLocal { get; init; }
}
