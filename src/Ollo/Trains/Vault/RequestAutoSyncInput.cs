namespace Ollo.Trains.Vault;

public sealed record RequestAutoSyncInput
{
    /// <summary>The vault to sync; only "notes" so far, which is also what none means.</summary>
    public string? Vault { get; init; }
}
