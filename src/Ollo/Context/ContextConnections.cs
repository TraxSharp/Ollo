using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Ollo.Summaries;

namespace Ollo.Context;

/// <summary>
/// A context source's connections: to exactly its own host and port, and nowhere else, as the cloud model's are
/// (<see cref="Cloud.CloudConnections"/>). Over HTTPS, or plain HTTP only to this Mac or your own network (a context
/// server run locally, <c>http://localhost:5410</c>), checked by the addresses each connection actually goes to. No redirect
/// is followed, and the certificate is always checked.
/// </summary>
public sealed class ContextConnections(Uri baseUrl, Func<string, CancellationToken, Task<IPAddress[]>> resolve)
{
    public static ContextConnections For(Uri baseUrl) => new(baseUrl, (host, ct) => Dns.GetHostAddressesAsync(host, ct));

    public Uri BaseUrl => baseUrl;

    public SocketsHttpHandler Handler() =>
        new()
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            UseProxy = false,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            ConnectCallback = Connect,
        };

    /// <summary>Why <paramref name="url"/> may not be reached, or null.</summary>
    public string? Refusal(Uri? url)
    {
        if (url is null || !string.Equals(url.IdnHost, baseUrl.IdnHost, StringComparison.OrdinalIgnoreCase) || url.Port != baseUrl.Port)
            return $"Ollo reaches only {baseUrl.Authority} for this source, and {url?.Authority} isn't it.";
        if (!string.Equals(url.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal) && !string.Equals(url.Scheme, Uri.UriSchemeHttp, StringComparison.Ordinal))
            return $"{url} is neither HTTPS nor HTTP.";
        return null;
    }

    /// <summary>Why the configured address can't be used at all, or null: HTTPS, or HTTP to a private name or address.</summary>
    public static string? Problem(string url, out Uri? parsed)
    {
        parsed = null;
        if (!Uri.TryCreate(url.Trim().TrimEnd('/'), UriKind.Absolute, out var u) || u.Scheme is not ("https" or "http"))
            return $"'{url}' isn't an http or https address.";
        if (string.Equals(u.Scheme, Uri.UriSchemeHttp, StringComparison.Ordinal) && !PrivateNetwork.IsPrivateName(u.IdnHost) && !(IPAddress.TryParse(u.IdnHost, out var ip) && PrivateNetwork.IsPrivate(ip)))
            return $"{u.Authority} is reached over plain HTTP, which Ollo allows only on this Mac or your own network. Use its https:// address.";
        parsed = u;
        return null;
    }

    private async ValueTask<Stream> Connect(SocketsHttpConnectionContext context, CancellationToken ct)
    {
        var asked = context.InitialRequestMessage.RequestUri;
        if (Refusal(asked) is { } why)
            throw new HttpRequestException(why);
        var endpoint = context.DnsEndPoint;
        if (!string.Equals(endpoint.Host, baseUrl.IdnHost, StringComparison.OrdinalIgnoreCase) || endpoint.Port != baseUrl.Port)
            throw new HttpRequestException(string.Create(CultureInfo.InvariantCulture, $"Ollo reaches only {baseUrl.Authority} for this source, not {endpoint.Host}:{endpoint.Port}."));
        var addresses = IPAddress.TryParse(endpoint.Host, out var literal) ? [literal] : await resolve(endpoint.Host, ct).ConfigureAwait(false);
        if (addresses.Length == 0)
            throw new HttpRequestException($"The name {endpoint.Host} has no address.");
        if (string.Equals(asked?.Scheme, Uri.UriSchemeHttp, StringComparison.Ordinal) && addresses.FirstOrDefault(a => !PrivateNetwork.IsPrivate(a)) is { } outside)
            throw new HttpRequestException($"{endpoint.Host} is at {outside.ToString()}, outside your own network, so Ollo won't reach it over plain HTTP.");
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
}
