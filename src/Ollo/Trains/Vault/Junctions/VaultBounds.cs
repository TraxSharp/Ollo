namespace Ollo.Trains.Vault.Junctions;

/// <summary>
/// How much of what the Mac sends the vault keeps. Chosen so a vault with all of them full still fits a snapshot
/// (64 KiB): more is cut, never refused, since a refused Finished would leave the page on Syncing until it times out.
/// </summary>
internal static class VaultBounds
{
    /// <summary>Meetings with changes not yet pushed (67 bytes each in the snapshot).</summary>
    public const int Changed = 500;

    public const int Conflicts = 50;

    public const int Conflict = 300;

    /// <summary>The end of git's output kept for a failed sync.</summary>
    public const int Error = 2000;
}
