using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ollo.Audio;
using Ollo.Tests.Fakes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Ollo.Tests.IntegrationTests;

/// <summary>
/// <c>POST /identity</c>: the server proves it holds the user or sync key, without a key and without sending one, so
/// a client can check who answers before it sends its key. The proof is checked here the way clients compute it.
/// </summary>
[TestFixture]
public class IdentityTests
{
    private const string SyncKey = "test-sync-key-0123456789abcdef0123456789";
    private const string UserKey = "test-user-key-0123456789abcdef0123456789";

    /// <summary>Proofs a minute before the server says 429 (Intake/Identity.cs).</summary>
    private const int PerMinute = 60;

    private string _root = "";
    private WebApplicationFactory<Program>? _app;

    [SetUp]
    public void Start()
    {
        _root = Path.Combine(Path.GetTempPath(), "ollo-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        var tools = new FakeTools();
        _app = new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
            host.UseEnvironment("Production")
                .UseSetting("Ollo:DataRoot", _root)
                .UseSetting("Ollo:Keys:Sync", SyncKey)
                .UseSetting("Ollo:Keys:User", UserKey)
                .UseSetting("Ollo:ModelUrl", "http://127.0.0.1:9/v1")
                .ConfigureServices(services => services.Replace(ServiceDescriptor.Singleton<IToolRunner>(tools)))
        );
    }

    [TearDown]
    public async ValueTask Stop()
    {
        if (_app is not null)
            await _app.DisposeAsync().ConfigureAwait(false);
        Directory.Delete(_root, recursive: true);
    }

    [TestCase("user", UserKey, TestName = "The server proves it holds the user key")]
    [TestCase("sync", SyncKey, TestName = "The server proves it holds the sync key")]
    public async Task TheProof_IsTheHmacOfTheNonce_UnderThatKey(string which, string key)
    {
        var nonce = Nonce();

        using var response = await Ask(new { nonce, key = which }).ConfigureAwait(false);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var proof = await Field(response, "proof").ConfigureAwait(false);
        var expected = HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes("ollo-identity:" + nonce));
        Assert.That(proof, Is.EqualTo(Convert.ToBase64String(expected).TrimEnd('=').Replace('+', '-').Replace('/', '_')));
        Assert.That(proof, Does.Not.Contain(key));
    }

    [Test]
    public async Task EachKey_GivesADifferentProof()
    {
        var nonce = Nonce();
        using var user = await Ask(new { nonce, key = "user" }).ConfigureAwait(false);
        using var sync = await Ask(new { nonce, key = "sync" }).ConfigureAwait(false);

        Assert.That(await Field(user, "proof").ConfigureAwait(false), Is.Not.EqualTo(await Field(sync, "proof").ConfigureAwait(false)));
    }

    [TestCase(42, TestName = "A nonce one character short is refused")]
    [TestCase(44, TestName = "A nonce one character long is refused")]
    public async Task ANonceOfTheWrongLength_IsRefused(int length)
    {
        using var response = await Ask(new { nonce = new string('A', length), key = "user" }).ConfigureAwait(false);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await Field(response, "problem").ConfigureAwait(false), Is.EqualTo("BAD_NONCE"));
    }

    [TestCase("abcdefghijklmnopqrstuvwxyz0123456789ABCDEF+", TestName = "A nonce in plain base64 is refused")]
    [TestCase("abcdefghijklmnopqrstuvwxyz0123456789ABCDE=", TestName = "A padded nonce is refused")]
    [TestCase("abcdefghijklmnopqrstuvwxyz0123456789ABCD\n", TestName = "A nonce with a line break is refused")]
    [TestCase(null, TestName = "A missing nonce is refused")]
    public async Task ANonceThatIsNotBase64Url_IsRefused(string? nonce)
    {
        using var response = await Ask(new { nonce, key = "user" }).ConfigureAwait(false);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [TestCase("operator")]
    [TestCase("User")]
    [TestCase(null)]
    public async Task AKeyThatIsNotUserOrSync_IsRefused(string? key)
    {
        using var response = await Ask(new { nonce = Nonce(), key }).ConfigureAwait(false);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await Field(response, "problem").ConfigureAwait(false), Is.EqualTo("BAD_KEY"));
    }

    [Test]
    public async Task AnotherHostName_IsRefused_AsOnEveryRoute()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/identity") { Content = JsonContent.Create(new { nonce = Nonce(), key = "user" }) };
        request.Headers.Host = "ollo.example.com";

        using var response = await App.CreateClient().SendAsync(request).ConfigureAwait(false);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await response.Content.ReadAsStringAsync().ConfigureAwait(false), Does.Not.Contain("proof"));
    }

    [Test]
    public async Task ProofsAreRateLimited()
    {
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i <= PerMinute; i++)
        {
            using var response = await Ask(new { nonce = Nonce(), key = "user" }).ConfigureAwait(false);
            statuses.Add(response.StatusCode);
        }

        Assert.That(statuses.Take(PerMinute), Is.All.EqualTo(HttpStatusCode.OK));
        Assert.That(statuses[^1], Is.EqualTo(HttpStatusCode.TooManyRequests));
    }

    private WebApplicationFactory<Program> App => _app ?? throw new InvalidOperationException("Not started.");

    private static string Nonce() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private Task<HttpResponseMessage> Ask(object body) => App.CreateClient().PostAsJsonAsync("/identity", body);

    private static async Task<string?> Field(HttpResponseMessage response, string name)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        return json.RootElement.TryGetProperty(name, out var value) ? value.GetString() : null;
    }
}
