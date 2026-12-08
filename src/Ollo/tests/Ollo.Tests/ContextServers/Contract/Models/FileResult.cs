namespace Ollo.Tests.ContextServers.Contract.Models;

public record FileResult
{
    public string? Url { get; init; }

    public string? Title { get; init; }

    public global::Ollo.Tests.ContextServers.Contract.Models.Problem? Problem { get; init; }
}
