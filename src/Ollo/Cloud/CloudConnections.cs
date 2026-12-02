using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using Ollo.Summaries;

namespace Ollo.Cloud;

/// <summary>
/// The cloud model's connections: to exactly the chosen provider's host and port, over HTTPS, and nowhere else. Through a
/// proxy (the Docker-only setup's egress), the proxy itself must be on this machine or your own network, and the host the
/// tunnel is for must be the provider's. No redirect is followed (<see cref="Handler"/>), and the certificate is always
/// checked.
/// </summary>
public sealed class CloudConnections(CloudSetup setup, Func<string, CancellationToken, Task<IPAddress[]>> resolve)
{
    public static CloudConnections For(CloudSetup setup) => new(setup, (host, ct) => Dns.GetHostAddressesAsync(host, ct));

    /// <summary>
    /// The handler every cloud request goes through. <paramref name="trust"/> is for the tests only: a root that signs
    /// their fake provider's certificate, checked like any other (name and chain); production passes none.
    /// </summary>
    public static SocketsHttpHandler Handler(CloudConnections connections, X509Certificate2? trust = null)
    {
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            ConnectCallback = connections.Connect,
        };
        if (trust is not null)
        {
            var policy = new X509ChainPolicy { TrustMode = X509ChainTrustMode.CustomRootTrust, RevocationMode = X509RevocationMode.NoCheck };
            policy.CustomTrustStore.Add(trust);
            handler.SslOptions.CertificateChainPolicy = policy;
        }
        return handler;
    }

    public async ValueTask<Stream> Connect(SocketsHttpConnectionContext context, CancellationToken ct)
    {
        var asked = context.InitialRequestMessage;
        var endpoint = context.DnsEndPoint;
        // Through a proxy, the connection is the proxy's and the request a CONNECT for the tunnel: the tunnel must be for
        // the provider's host, and the proxy must be one of ours. Otherwise the request and the connection are the provider's.
        var tunnel = asked.Method == HttpMethod.Connect;
        var target = !tunnel ? asked.RequestUri : Uri.TryCreate($"https://{asked.Headers.Host}", UriKind.Absolute, out var through) ? through : null;
        if (Refusal(target) is { } why)
            throw new HttpRequestException(why);
        if (!tunnel && (!string.Equals(endpoint.Host, setup.Host, StringComparison.OrdinalIgnoreCase) || endpoint.Port != setup.Port))
            throw new HttpRequestException(Outside(string.Create(CultureInfo.InvariantCulture, $"{endpoint.Host}:{endpoint.Port}")));
        var addresses = IPAddress.TryParse(endpoint.Host, out var literal) ? [literal] : await resolve(endpoint.Host, ct).ConfigureAwait(false);
        if (tunnel && addresses.FirstOrDefault(a => !PrivateNetwork.IsPrivate(a)) is { } outside)
            throw new HttpRequestException($"Ollo reaches the cloud model only directly or through a proxy on your own network, and the proxy {endpoint.Host} is at {outside.ToString()}.");
        if (addresses.Length == 0)
            throw new HttpRequestException($"The name {endpoint.Host} has no address.");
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

    /// <summary>Why a request for <paramref name="url"/> may not go out, or null: it must be HTTPS to the provider's host and port.</summary>
    public string? Refusal(Uri? url)
    {
        if (!setup.On)
            return "No cloud model is on: Ollo reaches only the model server on this Mac or your own network.";
        if (url is null || !string.Equals(url.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal))
            return $"Ollo reaches the cloud model only over HTTPS, and {url} isn't.";
        if (!string.Equals(url.IdnHost, setup.Host, StringComparison.OrdinalIgnoreCase) || url.Port != setup.Port)
            return Outside(url.Authority);
        return null;
    }

    private string Outside(string what) =>
        $"Ollo reaches only the cloud model you chose ({setup.Host}) and the model server on this Mac or your own network, and {what} is neither.";
}
