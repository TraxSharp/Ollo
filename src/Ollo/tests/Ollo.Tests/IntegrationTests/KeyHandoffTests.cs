using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Ollo.Audio;
using Ollo.Intake;
using Ollo.Tests.Fakes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Ollo.Tests.IntegrationTests;

/// <summary>
/// "Open in Browser" hands the page the user key through a one-time code: only the user key mints one, the code is
/// good once and for a minute, and only the newest sixteen are kept.
/// </summary>
[TestFixture]
public class KeyHandoffTests
{
    private const string SyncKey = "test-sync-key-0123456789abcdef0123456789";
    private const string UserKey = "test-user-key-0123456789abcdef0123456789";

    private string _root = "";
    private WebApplicationFactory<Program>? _app;

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }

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

    [Test]
    public async Task TheUserKey_MintsACode_ThatIsRedeemedForTheKey_Once()
    {
        using var minted = await Mint(UserKey).ConfigureAwait(false);
        Assert.That(minted.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var code = await Field(minted, "code").ConfigureAwait(false) ?? "";
        Assert.That(code, Does.Match("^[A-Za-z0-9_-]{43}$"));

        using (var redeemed = await Redeem(code).ConfigureAwait(false))
        {
            Assert.That(redeemed.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(await Field(redeemed, "key").ConfigureAwait(false), Is.EqualTo(UserKey));
        }
        using var again = await Redeem(code).ConfigureAwait(false);
        Assert.That(again.StatusCode, Is.EqualTo(HttpStatusCode.NotFound), "good once");
    }

    [TestCase(SyncKey, HttpStatusCode.Forbidden, TestName = "The sync key cannot mint a handoff code")]
    [TestCase(null, HttpStatusCode.Unauthorized, TestName = "No key cannot mint a handoff code")]
    public async Task OnlyTheUserKey_MintsACode(string? key, HttpStatusCode expected)
    {
        using var minted = await Mint(key).ConfigureAwait(false);

        Assert.That(minted.StatusCode, Is.EqualTo(expected));
    }

    [Test]
    public async Task AWrongCode_IsNotFound()
    {
        using var minted = await Mint(UserKey).ConfigureAwait(false);
        var code = await Field(minted, "code").ConfigureAwait(false) ?? "";
        var wrong = (code[0] == 'A' ? "B" : "A") + code[1..];

        using var redeemed = await Redeem(wrong).ConfigureAwait(false);

        Assert.That(redeemed.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(await Field(redeemed, "key").ConfigureAwait(false), Is.Null);
        using var right = await Redeem(code).ConfigureAwait(false);
        Assert.That(right.StatusCode, Is.EqualTo(HttpStatusCode.OK), "a wrong guess does not spend the code");
    }

    [Test]
    public void ACode_ExpiresAfterAMinute()
    {
        var clock = new Clock();
        var handoffs = new KeyHandoffs(clock);
        var early = handoffs.Mint("the-key");
        var late = handoffs.Mint("the-key");

        clock.Now += TimeSpan.FromSeconds(59);
        Assert.That(handoffs.Redeem(early), Is.EqualTo("the-key"));
        clock.Now += TimeSpan.FromSeconds(1);
        Assert.That(handoffs.Redeem(late), Is.Null);
    }

    [Test]
    public void OnlyTheNewestSixteen_AreKept()
    {
        var handoffs = new KeyHandoffs(new Clock());
        var codes = Enumerable.Range(0, KeyHandoffs.MaxOpen + 1).Select(_ => handoffs.Mint("the-key")).ToList();

        Assert.That(handoffs.Redeem(codes[0]), Is.Null, "the oldest is dropped");
        Assert.That(codes.Skip(1).Select(handoffs.Redeem), Is.All.EqualTo("the-key"));
        Assert.That(handoffs.Redeem(code: null), Is.Null);
        Assert.That(handoffs.Redeem(""), Is.Null);
    }

    private WebApplicationFactory<Program> App => _app ?? throw new InvalidOperationException("Not started.");

    private async Task<HttpResponseMessage> Mint(string? key)
    {
        var client = App.CreateClient();
        if (key is not null)
            client.DefaultRequestHeaders.Add("X-Api-Key", key);
        using var empty = new StringContent(content: "");
        return await client.PostAsync(new Uri("/key-handoff", UriKind.Relative), empty).ConfigureAwait(false);
    }

    private Task<HttpResponseMessage> Redeem(string code) =>
        App.CreateClient().PostAsJsonAsync(new Uri("/key-handoff/redeem", UriKind.Relative), new { code });

    private static async Task<string?> Field(HttpResponseMessage response, string name)
    {
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        return doc.RootElement.TryGetProperty(name, out var v) ? v.GetString() : null;
    }
}
