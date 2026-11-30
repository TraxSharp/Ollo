namespace Ollo.Machines;

public sealed record VaultRequestInput
{
    public string RequestId { get; init; } = "";

    public string RequestedAt { get; init; } = "";

    /// <summary>Started by the Mac's sync job (auto-sync), not by Sync now.</summary>
    public bool Auto { get; init; }
}
