using System.ComponentModel.DataAnnotations;

namespace Ollo.Machines;

/// <summary>
/// The vault as last reported. Every field is optional, so the machine can start before the Mac has said anything
/// (and so a field added later does not fail older snapshots).
/// </summary>
public sealed record VaultContext
{
    [MaxLength(40)]
    public string? Name { get; init; }

    /// <summary>The remote's URL, as git has it.</summary>
    [MaxLength(300)]
    public string? Remote { get; init; }

    /// <summary>When the Mac last looked at the vault (each run that something changed, and at least every 10 min).</summary>
    [MaxLength(40)]
    public string? CheckedAt { get; init; }

    /// <summary>The meetings whose notes have changes not yet pushed.</summary>
    [MaxLength(2000)]
    public string[]? Changed { get; init; }

    /// <summary>How many files differ from what was last pushed (including notes of meetings recorded by others).</summary>
    public int? ChangedFiles { get; init; }

    [MaxLength(40)]
    public string? RequestId { get; init; }

    [MaxLength(40)]
    public string? RequestedAt { get; init; }

    [MaxLength(40)]
    public string? SyncedAt { get; init; }

    /// <summary>The commit the vault was at after the last sync.</summary>
    [MaxLength(64)]
    public string? Head { get; init; }

    public int? Pulled { get; init; }

    public int? Pushed { get; init; }

    /// <summary>Files where two people changed the same lines: the other side was kept as a conflict copy beside it.</summary>
    [MaxLength(200)]
    public string[]? Conflicts { get; init; }

    [MaxLength(2000)]
    public string? Error { get; init; }

    [MaxLength(40)]
    public string? FailedAt { get; init; }

    /// <summary>Whether the Mac's sync job syncs on its own once notes are quiet; null (never set) is on.</summary>
    public bool? AutoSync { get; init; }

    /// <summary>Whether the last sync was started by the sync job rather than Sync now.</summary>
    public bool? LastAuto { get; init; }
}
