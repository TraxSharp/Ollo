namespace Ollo.Machines;

public sealed record VaultFailedInput
{
    public string Error { get; init; } = "";

    public string FailedAt { get; init; } = "";
}
