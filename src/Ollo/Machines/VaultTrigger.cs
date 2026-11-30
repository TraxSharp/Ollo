namespace Ollo.Machines;

public enum VaultTrigger
{
    /// <summary>Sync: the vault's local state (remote, changes not yet pushed), checked without the network.</summary>
    Report,

    /// <summary>Sync: the vault has no remote.</summary>
    Unconfigured,

    /// <summary>User: the page's Sync now.</summary>
    Request,

    /// <summary>Sync: the Mac picked the request up.</summary>
    Started,

    /// <summary>Sync: committed, merged what others pushed, and pushed.</summary>
    Finished,

    /// <summary>Sync: git failed.</summary>
    Fail,

    /// <summary>User: turns auto-sync on or off. Allowed in every state.</summary>
    SetAutoSync,
}
