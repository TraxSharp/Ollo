namespace Ollo.Machines;

/// <summary>Where the notes vault is with its GitHub repo, as the Mac's sync job last said.</summary>
public enum VaultState
{
    /// <summary>The vault is a git repo with no remote yet (or the Mac has not reported).</summary>
    NotSetUp,

    /// <summary>The vault has a remote; nothing is being synced.</summary>
    Idle,

    /// <summary>You pressed Sync; waiting for the Mac's sync job to pick it up (within 30 s).</summary>
    SyncRequested,

    /// <summary>The Mac is committing, pulling and pushing.</summary>
    Syncing,

    /// <summary>The last sync failed, or the Mac never picked the request up.</summary>
    Failed,
}
