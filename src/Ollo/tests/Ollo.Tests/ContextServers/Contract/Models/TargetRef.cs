namespace Ollo.Tests.ContextServers.Contract.Models;

public record TargetRef
{
    public required global::Ollo.Tests.ContextServers.Contract.Models.TargetType Type { get; init; }

    public required string Id { get; init; }
}
