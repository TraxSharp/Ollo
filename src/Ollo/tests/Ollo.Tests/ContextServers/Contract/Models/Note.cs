namespace Ollo.Tests.ContextServers.Contract.Models;

public record Note
{
    public required string Label { get; init; }

    public required string Text { get; init; }

    public string? Url { get; init; }
}
