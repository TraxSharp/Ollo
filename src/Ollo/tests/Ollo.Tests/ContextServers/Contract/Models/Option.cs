namespace Ollo.Tests.ContextServers.Contract.Models;

public record Option
{
    public required string Label { get; init; }

    public string? Description { get; init; }

    public required bool Recommended { get; init; }
}
