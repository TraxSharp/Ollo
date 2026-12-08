namespace Ollo.Tests.ContextServers.Contract.Models;

public record JoinInput
{
    public required string IdempotencyKey { get; init; }

    public required string Session { get; init; }

    public required string Meeting { get; init; }

    public required string Date { get; init; }
}
