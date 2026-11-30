namespace Ollo.Machines;

public sealed record VaultFinishedInput
{
    public string SyncedAt { get; init; } = "";

    public string? Head { get; init; }

    public int Pulled { get; init; }

    public int Pushed { get; init; }

    public string[] Conflicts { get; init; } = [];

    public string[] Changed { get; init; } = [];

    public int ChangedFiles { get; init; }
}
