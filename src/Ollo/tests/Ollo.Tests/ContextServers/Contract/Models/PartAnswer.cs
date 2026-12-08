namespace Ollo.Tests.ContextServers.Contract.Models;

public record PartAnswer
{
    public required global::System.Collections.Generic.IReadOnlyList<string> Selected { get; init; }

    public string? Other { get; init; }
}
