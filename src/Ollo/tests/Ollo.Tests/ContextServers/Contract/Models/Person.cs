namespace Ollo.Tests.ContextServers.Contract.Models;

public record Person
{
    public required string Login { get; init; }

    public string? Name { get; init; }
}
