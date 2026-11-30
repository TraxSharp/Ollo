namespace Ollo.Machines;

public sealed record VaultReportInput
{
    public string? Remote { get; init; }

    public string? CheckedAt { get; init; }

    public string[] Changed { get; init; } = [];

    public int ChangedFiles { get; init; }
}
