using System.Net;
using System.Net.Sockets;
using System.Text;
using Ollo.Audio;
using Ollo.Summaries;

namespace Ollo.Tests.UnitTests;

/// <summary>
/// The model server is on this Mac or your own network, never the internet: the table of ranges, the names allowed as
/// they are, the startup check of the model URL, and the check on every connection the model calls make.
/// </summary>
[TestFixture]
public class PrivateNetworkTests
{
    [TestCase("127.0.0.1", TestName = "Loopback, first address")]
    [TestCase("127.255.255.254", TestName = "Loopback, last address")]
    [TestCase("::1", TestName = "Loopback (IPv6)")]
    [TestCase("10.0.0.1", TestName = "10/8, first")]
    [TestCase("10.255.255.254", TestName = "10/8, last")]
    [TestCase("172.16.0.1", TestName = "172.16/12, first")]
    [TestCase("172.31.255.254", TestName = "172.16/12, last")]
    [TestCase("192.168.0.1", TestName = "192.168/16, first")]
    [TestCase("192.168.255.254", TestName = "192.168/16, last")]
    [TestCase("100.64.0.1", TestName = "Tailscale 100.64/10, first")]
    [TestCase("100.127.255.254", TestName = "Tailscale 100.64/10, last")]
    [TestCase("fd7a:115c:a1e0::1", TestName = "Tailscale IPv6")]
    [TestCase("fc00::1", TestName = "Unique local, first")]
    [TestCase("fdff:ffff:ffff:ffff::1", TestName = "Unique local, last")]
    [TestCase("fe80::1", TestName = "Link-local IPv6")]
    [TestCase("fe80::1%4", TestName = "Link-local IPv6 with a zone")]
    [TestCase("febf:ffff::1", TestName = "Link-local IPv6, last")]
    [TestCase("::ffff:192.168.1.10", TestName = "A private IPv4 address written as IPv6")]
    [TestCase("::ffff:127.0.0.1", TestName = "Loopback written as IPv6")]
    public void APrivateAddress_IsAllowed(string address) => Assert.That(PrivateNetwork.IsPrivate(IPAddress.Parse(address)), Is.True);

    [TestCase("8.8.8.8", TestName = "A public address")]
    [TestCase("1.1.1.1", TestName = "Another public address")]
    [TestCase("9.255.255.255", TestName = "Just below 10/8")]
    [TestCase("11.0.0.0", TestName = "Just above 10/8")]
    [TestCase("172.15.255.255", TestName = "Just below 172.16/12")]
    [TestCase("172.32.0.0", TestName = "Just above 172.16/12")]
    [TestCase("192.167.255.255", TestName = "Just below 192.168/16")]
    [TestCase("192.169.0.0", TestName = "Just above 192.168/16")]
    [TestCase("100.63.255.255", TestName = "Just below 100.64/10")]
    [TestCase("100.128.0.0", TestName = "Just above 100.64/10")]
    [TestCase("169.254.169.254", TestName = "IPv4 link-local, a cloud's metadata service")]
    [TestCase("0.0.0.0", TestName = "The unspecified address")]
    [TestCase("255.255.255.255", TestName = "Broadcast")]
    [TestCase("::", TestName = "The unspecified IPv6 address")]
    [TestCase("2001:4860:4860::8888", TestName = "A public IPv6 address")]
    [TestCase("fbff:ffff::1", TestName = "Just below fc00::/7")]
    [TestCase("fec0::1", TestName = "Just above fe80::/10")]
    [TestCase("::ffff:8.8.8.8", TestName = "A public IPv4 address written as IPv6")]
    [TestCase("64:ff9b::808:808", TestName = "A public IPv4 address through NAT64")]
    public void APublicAddress_IsRefused(string address) => Assert.That(PrivateNetwork.IsPrivate(IPAddress.Parse(address)), Is.False);

    [TestCase("localhost", true)]
    [TestCase("LOCALHOST.", true)]
    [TestCase("host.docker.internal", true)]
    [TestCase("studio.local", true)]
    [TestCase("gpu.tail1234.ts.net", true)]
    [TestCase("local", false)]
    [TestCase("ts.net", false)]
    [TestCase("evil-ts.net", false)]
    [TestCase("localhost.example.com", false)]
    [TestCase("example.com", false)]
    [TestCase("studio.lan", false)]
    public void Names_AllowedAsTheyAre(string host, bool allowed) => Assert.That(PrivateNetwork.IsPrivateName(host), Is.EqualTo(allowed));

    [TestCase("http://localhost:1234/v1", TestName = "LM Studio on this Mac")]
    [TestCase("http://127.0.0.1:11434/v1", TestName = "Ollama on this Mac")]
    [TestCase("http://192.168.1.20:1234/v1", TestName = "A machine on the home network")]
    [TestCase("http://[fd12::5]:8080/v1", TestName = "A unique local IPv6 address")]
    [TestCase("https://gpu.tail1234.ts.net/v1", TestName = "A Tailscale name")]
    [TestCase("http://studio.local:1234/v1", TestName = "An mDNS name")]
    [TestCase("http://host.docker.internal:1234/v1", TestName = "The Docker-only setup's model server")]
    [TestCase("http://studio.lan:1234/v1", TestName = "A name that resolves to a private address")]
    [TestCase("http://not-there-yet:1234/v1", TestName = "A name that does not resolve yet (checked when it connects)")]
    public async Task AModelUrlOnYourNetwork_IsAllowedAtStartup(string url) =>
        Assert.That(await PrivateNetwork.Refusal(url, Resolve, CancellationToken.None).ConfigureAwait(false), Is.Null);

    [TestCase("http://8.8.8.8:1234/v1", TestName = "A public address is refused at startup")]
    [TestCase("http://[::ffff:8.8.8.8]:1234/v1", TestName = "A public address written as IPv6 is refused at startup")]
    [TestCase("https://api.example.com/v1", TestName = "A name that resolves to a public address is refused at startup")]
    [TestCase("http://mixed.example/v1", TestName = "A name with one public address among private ones is refused at startup")]
    [TestCase("ftp://192.168.1.20/v1", TestName = "A model URL that is not http is refused at startup")]
    public async Task AModelUrlOutsideYourNetwork_IsRefusedAtStartup(string url) =>
        Assert.That(await PrivateNetwork.Refusal(url, Resolve, CancellationToken.None).ConfigureAwait(false), Is.Not.Null);

    [Test]
    public async Task TheRefusal_SaysWhereTheModelServerMayBe() =>
        Assert.That(await PrivateNetwork.Refusal("https://api.example.com/v1", Resolve, CancellationToken.None).ConfigureAwait(false), Does.Contain("only on this Mac or your own network").And.Contain("93.184.216.34"));

    [Test]
    public async Task AConnection_ToANameThatResolvesToAPublicAddress_IsRefused_BeforeConnecting()
    {
        using var http = Client("http://studio.lan:1234/v1", (_, _) => Task.FromResult(new[] { IPAddress.Parse("93.184.216.34") }));

        var refused = await Refused(() => http.GetAsync(new Uri("http://studio.lan:9/v1/models"))).ConfigureAwait(false);

        Assert.That(refused.ToString(), Does.Contain("only on this Mac or your own network"));
    }

    [Test]
    public async Task AConnection_ToANameWithOnePublicAddress_IsRefused()
    {
        using var http = Client("http://studio.lan:1234/v1", (_, _) => Task.FromResult(new[] { IPAddress.Loopback, IPAddress.Parse("8.8.8.8") }));

        await Refused(() => http.GetAsync(new Uri("http://studio.lan:9/v1/models"))).ConfigureAwait(false);
    }

    [Test]
    public async Task AConnection_ToAPublicAddress_IsRefused()
    {
        using var http = Client("http://localhost:1234/v1", Resolve);

        await Refused(() => http.GetAsync(new Uri("http://8.8.8.8:9/v1/models"))).ConfigureAwait(false);
    }

    [Test]
    public async Task AConnection_GoesToTheAddressesThatWereChecked()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var asked = new List<string>();
        using var http = Client("http://studio.lan:1234/v1", (host, _) =>
        {
            asked.Add(host);
            return Task.FromResult(new[] { IPAddress.Loopback });
        });

        var served = Serve(listener);
        using var response = await http.GetAsync(new Uri($"http://studio.lan:{port.ToString(System.Globalization.CultureInfo.InvariantCulture)}/v1/models")).ConfigureAwait(false);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await served.ConfigureAwait(false), Does.StartWith("GET /v1/models").And.Contain("Host: studio.lan"));
        Assert.That(asked, Is.EqualTo(new[] { "studio.lan" }), "resolved once, by the check");
    }

    [Test]
    public async Task ThroughAProxy_TheServerTheRequestIsFor_IsCheckedToo()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var proxy = new WebProxy(new Uri($"http://127.0.0.1:{port.ToString(System.Globalization.CultureInfo.InvariantCulture)}"));
        using var http = Client("http://host.docker.internal:1234/v1", Resolve, proxy);

        // A public server, through a private proxy.
        await Refused(() => http.GetAsync(new Uri("http://8.8.8.8:1234/v1/models"))).ConfigureAwait(false);

        var served = Serve(listener);
        using var response = await http.GetAsync(new Uri("http://host.docker.internal:1234/v1/models")).ConfigureAwait(false);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await served.ConfigureAwait(false), Does.StartWith("GET http://host.docker.internal:1234/v1/models"));
    }

    [Test]
    public async Task AModelSocket_StillCarriesEveryRequest()
    {
        var path = Path.Combine(Path.GetTempPath(), "ollo-llm-" + Guid.NewGuid().ToString("N")[..8] + ".sock");
        using var listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        listener.Bind(new UnixDomainSocketEndPoint(path));
        listener.Listen();
        try
        {
            using var http = new HttpClient(ModelClient.Handler(new OlloOptions { ModelUrl = "http://llm/v1", ModelSocket = path }));
            var served = Task.Run(async () =>
            {
                using var accepted = await listener.AcceptAsync().ConfigureAwait(false);
                using var stream = new NetworkStream(accepted);
                return await Answer(stream).ConfigureAwait(false);
            });

            using var response = await http.GetAsync(new Uri("http://llm/v1/models")).ConfigureAwait(false);

            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(await served.ConfigureAwait(false), Does.StartWith("GET /v1/models"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>A pretend DNS: one name private, one public, one mixed, the rest not found.</summary>
    private static IPAddress[] Lookup(string host) =>
        host switch
        {
            "studio.lan" => [IPAddress.Parse("192.168.1.20")],
            "api.example.com" => [IPAddress.Parse("93.184.216.34")],
            "mixed.example" => [IPAddress.Parse("10.0.0.5"), IPAddress.Parse("8.8.4.4")],
            _ => throw new SocketException((int)SocketError.HostNotFound),
        };

    private static Task<IPAddress[]> Resolve(string host, CancellationToken ct) => Task.FromResult(Lookup(host));

    private static HttpClient Client(string modelUrl, Func<string, CancellationToken, Task<IPAddress[]>> resolve, IWebProxy? proxy = null)
    {
        var handler = (SocketsHttpHandler)ModelClient.Handler(new OlloOptions { ModelUrl = modelUrl }, new PrivateConnections(resolve));
        handler.UseProxy = proxy is not null;
        handler.Proxy = proxy;
        return new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(10) };
    }

    /// <summary>Answers one request on <paramref name="listener"/> with 200, and returns the request's head.</summary>
    private static async Task<string> Serve(TcpListener listener)
    {
        using var client = await listener.AcceptTcpClientAsync().ConfigureAwait(false);
        return await Answer(client.GetStream()).ConfigureAwait(false);
    }

    private static async Task<string> Answer(Stream stream)
    {
        var head = new StringBuilder();
        var buffer = new byte[4096];
        while (!head.ToString().Contains("\r\n\r\n", StringComparison.Ordinal))
        {
            var read = await stream.ReadAsync(buffer).ConfigureAwait(false);
            if (read == 0)
                break;
            head.Append(Encoding.ASCII.GetString(buffer, 0, read));
        }
        await stream.WriteAsync("HTTP/1.1 200 OK\r\nContent-Length: 2\r\nConnection: close\r\n\r\nok"u8.ToArray()).ConfigureAwait(false);
        await stream.FlushAsync().ConfigureAwait(false);
        return head.ToString();
    }

    /// <summary>Runs <paramref name="call"/> and returns the refusal it fails with.</summary>
    private static async Task<HttpRequestException> Refused(Func<Task> call)
    {
        try
        {
            await call().ConfigureAwait(false);
        }
        catch (HttpRequestException e)
        {
            return e;
        }
        throw new AssertionException("The connection was not refused.");
    }
}
