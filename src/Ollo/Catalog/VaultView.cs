using Ollo.Machines;

namespace Ollo.Catalog;

/// <summary>The notes vault's sync with its GitHub repo, for the page.</summary>
public sealed record VaultView
{
    public static readonly VaultView Unknown = new() { State = "Unknown", Changed = [], Conflicts = [] };

    /// <summary>Unknown (the Mac has not reported), NotSetUp, Idle, SyncRequested, Syncing or Failed.</summary>
    public required string State { get; init; }

    public string? Remote { get; init; }

    public DateTimeOffset? CheckedAt { get; init; }

    public DateTimeOffset? SyncedAt { get; init; }

    public DateTimeOffset? RequestedAt { get; init; }

    public DateTimeOffset? FailedAt { get; init; }

    /// <summary>The meetings whose notes have changes not yet pushed.</summary>
    public required IReadOnlyList<string> Changed { get; init; }

    public int ChangedFiles { get; init; }

    public int? Pulled { get; init; }

    public int? Pushed { get; init; }

    public required IReadOnlyList<string> Conflicts { get; init; }

    public string? Error { get; init; }

    /// <summary>Whether the Mac's sync job syncs on its own once notes have been quiet a few minutes.</summary>
    public bool AutoSync { get; init; } = true;

    /// <summary>The last sync was started by auto-sync, not Sync now.</summary>
    public bool LastAuto { get; init; }

    public static VaultView Of(string state, VaultContext c) =>
        new()
        {
            State = state,
            Remote = c.Remote,
            CheckedAt = At(c.CheckedAt),
            SyncedAt = At(c.SyncedAt),
            RequestedAt = At(c.RequestedAt),
            FailedAt = At(c.FailedAt),
            Changed = c.Changed ?? [],
            ChangedFiles = c.ChangedFiles ?? 0,
            Pulled = c.Pulled,
            Pushed = c.Pushed,
            Conflicts = c.Conflicts ?? [],
            Error = c.Error,
            AutoSync = c.AutoSync ?? true,
            LastAuto = c.LastAuto ?? false,
        };

    private static DateTimeOffset? At(string? iso) =>
        DateTimeOffset.TryParse(iso, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out var at) ? at : null;
}
