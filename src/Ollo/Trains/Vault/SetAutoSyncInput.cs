namespace Ollo.Trains.Vault;

public sealed record SetAutoSyncInput
{
    public required bool Enabled { get; init; }
}
