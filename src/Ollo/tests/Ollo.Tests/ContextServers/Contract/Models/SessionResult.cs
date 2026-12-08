namespace Ollo.Tests.ContextServers.Contract.Models;

public record SessionResult
{
    public global::Ollo.Tests.ContextServers.Contract.Models.Session? Session { get; init; }

    public global::Ollo.Tests.ContextServers.Contract.Models.Problem? Problem { get; init; }
}
