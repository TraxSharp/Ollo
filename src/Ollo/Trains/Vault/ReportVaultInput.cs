namespace Ollo.Trains.Vault;

/// <summary>The vault as the Mac sees it, without the network: its remote (null for none) and what is not pushed yet.</summary>
public sealed record ReportVaultInput
{
    public string? Remote { get; init; }

    /// <summary>The meetings (by their note's <c>meeting</c> property) whose notes have changes not yet pushed.</summary>
    public IReadOnlyList<string>? Changed { get; init; }

    public int? ChangedFiles { get; init; }
}
