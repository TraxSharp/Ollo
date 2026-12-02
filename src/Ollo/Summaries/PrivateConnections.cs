using System.Net;
using System.Net.Sockets;

namespace Ollo.Summaries;

/// <summary>
/// The model server's connections (<see cref="ModelClient.Handler"/>, which every model call uses: summaries, decisions,
/// embeddings and LM Studio's own API). Each name is resolved once, every address it gives must be in
/// <see cref="PrivateNetwork.Ranges"/>, and the connection goes to those addresses, so a name cannot resolve to a public
/// address between the check and the connection. Through a proxy (the Docker-only setup's egress), the proxy is checked
/// the same way, and so is the server the request is for, by the rule the startup check uses.
/// </summary>
public sealed class PrivateConnections(Func<string, CancellationToken, Task<IPAddress[]>> resolve)
{
    /// <summary>Resolving with the system's DNS.</summary>
    public static PrivateConnections System { get; } = new((host, ct) => Dns.GetHostAddressesAsync(host, ct));

    public async ValueTask<Stream> Connect(SocketsHttpConnectionContext context, CancellationToken ct)
    {
        var target = context.InitialRequestMessage.RequestUri;
        var endpoint = context.DnsEndPoint;
        if (target is not null && !string.Equals(target.IdnHost, endpoint.Host, StringComparison.OrdinalIgnoreCase))
            await Check(target.IdnHost, byName: true, ct).ConfigureAwait(false);
        var addresses = await Check(endpoint.Host, byName: false, ct).ConfigureAwait(false);

        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(addresses, endpoint.Port, ct).ConfigureAwait(false);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    /// <summary>
    /// The addresses of <paramref name="host"/>, all private, or a refusal. With <paramref name="byName"/> (the server a
    /// proxy connects to, which this process never connects to itself), one of <see cref="PrivateNetwork.Names"/> passes
    /// as it is.
    /// </summary>
    private async Task<IPAddress[]> Check(string host, bool byName, CancellationToken ct)
    {
        if (byName && !IPAddress.TryParse(host, out _) && PrivateNetwork.IsPrivateName(host))
            return [];
        var addresses = IPAddress.TryParse(host, out var literal) ? [literal] : await resolve(host, ct).ConfigureAwait(false);
        if (addresses.Length == 0)
            throw new HttpRequestException($"The model server's name {host} has no address.");
        if (addresses.FirstOrDefault(a => !PrivateNetwork.IsPrivate(a)) is { } outside)
            throw new HttpRequestException(PrivateNetwork.Outside(host, outside));
        return addresses;
    }
}
