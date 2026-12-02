using System.Net;

namespace Ollo.Summaries;

/// <summary>
/// Where the model server may be: this Mac or your own network, never the internet. The model server reads every
/// transcript, so Ollo connects to it only at an address in <see cref="Ranges"/>, checked on every connection
/// (<see cref="PrivateConnections"/>), and refuses at startup a model URL that names anything else.
/// </summary>
/// <remarks>
/// The Mac app's Settings refuse an address by the same table (mac/Sources/Ollo). Names stand for an address only at
/// startup: <see cref="Names"/> are allowed by name, any other name by what it resolves to, and every connection is
/// checked by the addresses it actually goes to, so a name that later resolves to a public address is refused then.
/// IPv4's link-local range (169.254.0.0/16) is left out on purpose: on a cloud server it is the provider's metadata
/// service, not a model server.
/// </remarks>
public static class PrivateNetwork
{
    /// <summary>The address ranges a model server may be at, and what each one is.</summary>
    public static readonly IReadOnlyList<(IPNetwork Range, string What)> Ranges =
    [
        (IPNetwork.Parse("127.0.0.0/8"), "loopback (this Mac)"),
        (IPNetwork.Parse("::1/128"), "loopback (this Mac)"),
        (IPNetwork.Parse("10.0.0.0/8"), "private network (RFC 1918)"),
        (IPNetwork.Parse("172.16.0.0/12"), "private network (RFC 1918)"),
        (IPNetwork.Parse("192.168.0.0/16"), "private network (RFC 1918)"),
        (IPNetwork.Parse("100.64.0.0/10"), "Tailscale"),
        (IPNetwork.Parse("fd7a:115c:a1e0::/48"), "Tailscale"),
        (IPNetwork.Parse("fc00::/7"), "unique local (IPv6)"),
        (IPNetwork.Parse("fe80::/10"), "link-local (IPv6)"),
    ];

    /// <summary>Names allowed as they are: this Mac, Docker's name for the machine it runs on, Tailscale and mDNS names.</summary>
    public static readonly IReadOnlyList<string> Names = ["localhost", "host.docker.internal", "*.ts.net", "*.local"];

    /// <summary>Whether <paramref name="address"/> is in one of <see cref="Ranges"/> (an IPv4 address written as IPv6 counts as itself).</summary>
    public static bool IsPrivate(IPAddress address)
    {
        var a = address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
        if (a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6 && a.ScopeId != 0)
            a = new IPAddress(a.GetAddressBytes());
        return Ranges.Any(r => r.Range.Contains(a));
    }

    /// <summary>Whether <paramref name="host"/> is one of <see cref="Names"/>, or under one of its <c>*.</c> suffixes.</summary>
    public static bool IsPrivateName(string host)
    {
        var name = host.TrimEnd('.').ToLowerInvariant();
        return Names.Any(n =>
            n.StartsWith("*.", StringComparison.Ordinal)
                ? name.EndsWith(n[1..], StringComparison.Ordinal) && name.Length > n.Length - 1
                : string.Equals(name, n, StringComparison.Ordinal)
        );
    }

    /// <summary>
    /// Why the model URL is refused, or null when it is allowed: an address outside <see cref="Ranges"/>, or a name that
    /// is not one of <see cref="Names"/> and resolves (with <paramref name="resolve"/>) to such an address. A name that
    /// does not resolve yet is allowed: each connection is checked when it is made.
    /// </summary>
    public static async Task<string?> Refusal(string modelUrl, Func<string, CancellationToken, Task<IPAddress[]>> resolve, CancellationToken ct)
    {
        if (!Uri.TryCreate(modelUrl, UriKind.Absolute, out var url) || url.Scheme is not ("http" or "https"))
            return $"The model URL '{modelUrl}' is not an http:// or https:// address.";
        var host = url.IdnHost;
        if (IPAddress.TryParse(host, out var literal))
            return IsPrivate(literal) ? null : Outside(modelUrl, literal);
        if (IsPrivateName(host))
            return null;
        IPAddress[] addresses;
        try
        {
            addresses = await resolve(host, ct).ConfigureAwait(false);
        }
        catch (System.Net.Sockets.SocketException)
        {
            return null;
        }
        return addresses.FirstOrDefault(a => !IsPrivate(a)) is { } outside ? Outside(modelUrl, outside) : null;
    }

    /// <summary>The refusal for a connection to <paramref name="address"/>.</summary>
    public static string Outside(string what, IPAddress address) =>
        $"Ollo connects to a model server only on this Mac or your own network (loopback, a private or Tailscale address, "
        + $"or a .local name), and {what} is at {address.ToString()}, which is neither. Set Ollo:ModelUrl to a model server you run.";
}
