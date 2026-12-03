namespace Ollo.Context.Servers;

/// <summary>
/// The context servers set up (<see cref="ContextOptions.Servers"/>), one <see cref="ContextServer"/> per address, in
/// their order: the first of two on the same host (the same <see cref="ContextServer.Key"/>) is kept, the other logged
/// and left out.
/// </summary>
public sealed class ContextServerList : IDisposable
{
    public ContextServerList(IReadOnlyList<ContextServerOptions> servers, string dataRoot, TimeProvider clock, ILoggerFactory logs)
    {
        var log = logs.CreateLogger<ContextServer>();
        var all = new List<ContextServer>();
        foreach (var options in servers.Where(s => !string.IsNullOrWhiteSpace(s.Url)))
        {
            var server = new ContextServer(options, dataRoot, clock, log);
            if (all.Exists(s => string.Equals(s.Key, server.Key, StringComparison.Ordinal)))
            {
                log.LogWarning("Two context servers are set on {Server}: only the first is used", server.Key);
                server.Dispose();
                continue;
            }
            all.Add(server);
        }
        Servers = all;
    }

    public IReadOnlyList<ContextServer> Servers { get; }

    public void Dispose()
    {
        foreach (var server in Servers)
            server.Dispose();
    }
}
