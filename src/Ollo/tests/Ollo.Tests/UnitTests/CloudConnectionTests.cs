using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Ollo.Audio;
using Ollo.Cloud;

namespace Ollo.Tests.UnitTests;

/// <summary>
/// The cloud model's connections against a real HTTPS server on this machine, standing in for the provider at
/// <c>https://localhost:&lt;port&gt;/v1</c> (a custom provider): the chosen host only, HTTPS only, its certificate
/// checked, no redirect followed. Nothing here reaches the internet: other hosts are refused before any lookup.
/// </summary>
[TestFixture]
public class CloudConnectionTests
{
    private WebApplication? _server;
    private X509Certificate2? _trust;
    private int _port;
    private int _served;

    [OneTimeSetUp]
    public async Task Start()
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName("localhost");
        request.CertificateExtensions.Add(names.Build());
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(certificateAuthority: false, hasPathLengthConstraint: false, pathLengthConstraint: 0, critical: true));
        using var made = request.CreateSelfSigned(TimeProvider.System.GetUtcNow().AddMinutes(-5), TimeProvider.System.GetUtcNow().AddHours(1));
        var served = X509CertificateLoader.LoadPkcs12(made.Export(X509ContentType.Pfx), password: null);
        _trust = X509CertificateLoader.LoadCertificate(made.RawData);

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.WebHost.ConfigureKestrel(k => k.Listen(IPAddress.Loopback, 0, l => l.UseHttps(served)));
        var app = _server = builder.Build();
        app.Use(async (context, next) =>
        {
            Interlocked.Increment(ref _served);
            await next(context).ConfigureAwait(false);
        });
        app.MapGet("/v1/models", () => Results.Json(new { data = Array.Empty<object>() }));
        app.MapGet("/v1/redirect", () => Results.Redirect("https://example.org/elsewhere"));
        await app.StartAsync(CancellationToken.None).ConfigureAwait(false);
        _port = new Uri(app.Urls.First()).Port;
    }

    [OneTimeTearDown]
    public async Task Stop()
    {
        if (_server is not null)
            await _server.DisposeAsync().ConfigureAwait(false);
        _trust?.Dispose();
    }

    private Uri At(string scheme, string path) => new UriBuilder(scheme, "localhost", _port, path).Uri;

    private CloudSetup Setup() =>
        CloudSetup.From(new OlloOptions { Cloud = new CloudOptions { Provider = "custom", Url = At("https", "/v1").AbsoluteUri, Model = "m", Consent = "2026-12-02", ApiKey = "k" } });

    private HttpClient Client(Func<string, CancellationToken, Task<IPAddress[]>>? resolve = null, bool trusted = true, IWebProxy? proxy = null)
    {
        var connections = new CloudConnections(Setup(), resolve ?? ((host, ct) => Dns.GetHostAddressesAsync(host, ct)));
        var handler = CloudConnections.Handler(connections, trusted ? _trust : null);
        if (proxy is not null)
        {
            handler.Proxy = proxy;
            handler.UseProxy = true;
        }
        return new HttpClient(handler);
    }

    [Test]
    public async Task TheChosenHost_IsReached_OverHttps_WithItsCertificateChecked()
    {
        using var client = Client();

        using var response = await client.GetAsync(At("https", "/v1/models"), CancellationToken.None).ConfigureAwait(false);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task ARedirect_IsNotFollowed()
    {
        using var client = Client();
        var before = Volatile.Read(ref _served);

        using var response = await client.GetAsync(At("https", "/v1/redirect"), CancellationToken.None).ConfigureAwait(false);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.Headers.Location?.Host, Is.EqualTo("example.org"), "answered as it came, not followed");
        Assert.That(Volatile.Read(ref _served) - before, Is.EqualTo(1));
    }

    [Test]
    public void ACertificateNotTrusted_IsRefused()
    {
        using var client = Client(trusted: false);

        Assert.That(async () => await client.GetAsync(At("https", "/v1/models"), CancellationToken.None).ConfigureAwait(false), Throws.InstanceOf<HttpRequestException>());
    }

    [TestCase("https://example.com/v1/models", TestName = "Any other public host is refused, before it is looked up")]
    [TestCase("https://api.openai.com/v1/models", TestName = "Another provider's host is refused too")]
    [TestCase("https://127.0.0.1:{port}/v1/models", TestName = "The same server by another name is refused")]
    public void AnyOtherHost_IsRefused_BeforeItIsLookedUp(string url)
    {
        var looked = new List<string>();
        using var client = Client((host, _) =>
        {
            looked.Add(host);
            return Task.FromResult(new[] { IPAddress.Parse("93.184.216.34") });
        });

        Assert.That(async () => await client.GetAsync(new Uri(url.Replace("{port}", _port.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)), CancellationToken.None).ConfigureAwait(false),
            Throws.InstanceOf<HttpRequestException>().With.Message.Contains("Ollo reaches only the cloud model you chose (localhost)"));
        Assert.That(looked, Is.Empty);
    }

    [Test]
    public void PlainHttp_IsRefused_EvenToTheChosenHost()
    {
        using var client = Client();

        Assert.That(async () => await client.GetAsync(At("http", "/v1/models"), CancellationToken.None).ConfigureAwait(false),
            Throws.InstanceOf<HttpRequestException>().With.Message.Contains("only over HTTPS"));
    }

    [Test]
    public void AProxyOnTheInternet_IsRefused()
    {
        using var client = Client((_, _) => Task.FromResult(new[] { IPAddress.Parse("93.184.216.34") }), proxy: new WebProxy("http://proxy.example:3128"));

        Assert.That(async () => await client.GetAsync(At("https", "/v1/models"), CancellationToken.None).ConfigureAwait(false),
            Throws.InstanceOf<HttpRequestException>().With.Message.Contains("proxy on your own network"));
    }

    [Test]
    public void WithTheCloudModelOff_NothingGoesOut()
    {
        var connections = CloudConnections.For(CloudSetup.Off);

        Assert.That(connections.Refusal(new Uri("https://api.anthropic.com/v1/messages")), Does.Contain("No cloud model is on"));
    }

    [TestCase("anthropic", "https://api.anthropic.com/v1/messages", true, TestName = "Anthropic on: its API host is allowed")]
    [TestCase("anthropic", "https://api.openai.com/v1/chat/completions", false, TestName = "Anthropic on: OpenAI's host is not")]
    [TestCase("anthropic", "https://api.anthropic.com:8443/v1/messages", false, TestName = "Anthropic on: another port is not")]
    [TestCase("anthropic", "https://evil.api.anthropic.com/v1/messages", false, TestName = "Anthropic on: a subdomain is not")]
    [TestCase("openai", "https://api.openai.com/v1/chat/completions", true, TestName = "OpenAI on: its API host is allowed")]
    [TestCase("openai", "http://api.openai.com/v1/chat/completions", false, TestName = "OpenAI on: plain HTTP is not")]
    public void ThePresets_AllowExactlyTheirHost(string provider, string url, bool allowed)
    {
        var setup = CloudSetup.From(new OlloOptions { Cloud = new CloudOptions { Provider = provider, Consent = "2026-12-02", ApiKey = "k", Url = "https://ignored.example" } });

        Assert.That(CloudConnections.For(setup).Refusal(new Uri(url)), allowed ? Is.Null : Is.Not.Null);
    }
}
