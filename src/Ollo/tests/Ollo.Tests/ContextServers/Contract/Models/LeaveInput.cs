namespace Ollo.Tests.ContextServers.Contract.Models;

public record LeaveInput
{
    public required string IdempotencyKey { get; init; }

    public required string Session { get; init; }

    public required string Participant { get; init; }
}
