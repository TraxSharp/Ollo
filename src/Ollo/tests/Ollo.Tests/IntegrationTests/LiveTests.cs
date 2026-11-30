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
/// Live transcription's gates: startLive and endLive move the Live machine, and <c>/live/{id}/audio</c> takes audio only
/// for an open session, from the user key. Decoding itself needs the real models (ops: the live check in the app).
/// </summary>
[TestFixture]
public class LiveTests
{
    private const string SyncKey = "test-sync-key-0123456789abcdef0123456789";
    private const string UserKey = "test-user-key-0123456789abcdef0123456789";

    private string _root = "";
    private FakeTools _tools = new();
    private WebApplicationFactory<Program>? _app;

    [SetUp]
    public void Start()
    {
        _root = Path.Combine(Path.GetTempPath(), "ollo-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _tools = new FakeTools();
        var tools = _tools;
        _app = new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
            host.UseEnvironment("Production")
                .UseSetting("Ollo:DataRoot", _root)
                .UseSetting("Ollo:Keys:Sync", SyncKey)
                .UseSetting("Ollo:Keys:User", UserKey)
                .UseSetting("Ollo:ModelUrl", "http://127.0.0.1:9/v1") // no LM Studio here: summaries never start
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

    private static readonly string Id = Guid.NewGuid().ToString();
    private static readonly byte[] Piece = new byte[16000 * 2 * 2];

    [Test]
    public async Task AnOpenSession_TakesAudio_AndAfterEnd_RefusesIt_ButStillReads()
    {
        Assert.That(await Do("startLive", $"{{ id: \"{Id}\" }}", UserKey).ConfigureAwait(false), Is.EqualTo(("Live", (string?)null)));
        using (var audio = await Audio(Id, Piece, UserKey).ConfigureAwait(false))
        {
            Assert.That(audio.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            using var doc = JsonDocument.Parse(await audio.Content.ReadAsStringAsync().ConfigureAwait(false));
            Assert.That(doc.RootElement.GetProperty("ended").GetBoolean(), Is.False);
        }

        Assert.That(await Do("endLive", $"{{ id: \"{Id}\" }}", UserKey).ConfigureAwait(false), Is.EqualTo(("Ended", (string?)null)));

        using (var late = await Audio(Id, Piece, UserKey).ConfigureAwait(false))
            Assert.That(await Problem(late).ConfigureAwait(false), Is.EqualTo("ENDED"));
        using var lines = await App.CreateClient().SendAsync(Get($"/live/{Id}/lines", UserKey)).ConfigureAwait(false);
        Assert.That(lines.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await Do("startLive", $"{{ id: \"{Id}\" }}", UserKey).ConfigureAwait(false), Is.EqualTo(("Ended", "ENDED")));
        Assert.That((await Do("endLive", $"{{ id: \"{Id}\" }}", UserKey).ConfigureAwait(false)).Problem, Is.EqualTo("NO_TRANSITION"));
    }

    [Test]
    public async Task Audio_ForASessionNeverOpened_IsNoSession()
    {
        using var audio = await Audio(Id, Piece, UserKey).ConfigureAwait(false);

        Assert.That(audio.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(await Problem(audio).ConfigureAwait(false), Is.EqualTo("NO_SESSION"));
    }

    [TestCase(0, TestName = "An empty live piece is refused")]
    [TestCase(3, TestName = "A live piece that is not whole samples of both sides is refused")]
    [TestCase(16000 * 2 * 2 * 11, TestName = "A live piece over ten seconds is refused")]
    public async Task BadPieces_AreRefused(int bytes)
    {
        await Do("startLive", $"{{ id: \"{Id}\" }}", UserKey).ConfigureAwait(false);

        using var audio = await Audio(Id, new byte[bytes], UserKey).ConfigureAwait(false);

        Assert.That(await Problem(audio).ConfigureAwait(false), Is.EqualTo("BAD_AUDIO"));
    }

    [TestCase(SyncKey, HttpStatusCode.Forbidden, TestName = "The sync key cannot send live audio")]
    [TestCase(null, HttpStatusCode.Unauthorized, TestName = "No key cannot send live audio")]
    public async Task OnlyTheUserKey_MaySendAudio(string? key, HttpStatusCode expected)
    {
        await Do("startLive", $"{{ id: \"{Id}\" }}", UserKey).ConfigureAwait(false);

        using var audio = await Audio(Id, Piece, key).ConfigureAwait(false);

        Assert.That(audio.StatusCode, Is.EqualTo(expected));
    }

    [Test]
    public async Task TheSyncKey_CannotOpenLive()
    {
        using var response = await Post($"mutation {{ dispatch {{ startLive(input: {{ id: \"{Id}\" }}) {{ output {{ state }} }} }} }}", SyncKey)
            .ConfigureAwait(false);

        Assert.That(ErrorCodes(response), Does.Contain("TRAX_AUTHORIZATION"));
    }

    [Test]
    public async Task ANonGuidId_IsRefused()
    {
        Assert.That((await Do("startLive", "{ id: \"../../etc\" }", UserKey).ConfigureAwait(false)).Problem, Is.EqualTo("BAD_ID"));
    }

    private async Task<HttpResponseMessage> Audio(string id, byte[] body, string? key)
    {
        var client = App.CreateClient();
        if (key is not null)
            client.DefaultRequestHeaders.Add("X-Api-Key", key);
        using var content = new ByteArrayContent(body);
        return await client.PostAsync(new Uri($"/live/{id}/audio", UriKind.Relative), content).ConfigureAwait(false);
    }

    private static HttpRequestMessage Get(string path, string key)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
        request.Headers.Add("X-Api-Key", key);
        return request;
    }

    private WebApplicationFactory<Program> App => _app ?? throw new InvalidOperationException("Not started.");

    private static async Task<string?> Problem(HttpResponseMessage response)
    {
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        return doc.RootElement.GetProperty("problem").GetString();
    }

    private async Task<(string? State, string? Problem)> Do(string name, string input, string key)
    {
        using var response = await Post($"mutation {{ dispatch {{ {name}(input: {input}) {{ output {{ state problem }} }} }} }}", key)
            .ConfigureAwait(false);
        Assert.That(ErrorCodes(response), Is.Empty, response.RootElement.ToString());
        var output = response.RootElement.GetProperty("data").GetProperty("dispatch").GetProperty(name).GetProperty("output");
        return (Str(output, "state"), Str(output, "problem"));
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private async Task<JsonDocument> Post(string query, string? apiKey)
    {
        var client = App.CreateClient();
        if (apiKey is not null)
            client.DefaultRequestHeaders.Add("X-Api-Key", apiKey);
        var response = await client.PostAsJsonAsync("/trax/graphql", new { query }).ConfigureAwait(false);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
    }

    private static List<string?> ErrorCodes(JsonDocument response) =>
        response.RootElement.TryGetProperty("errors", out var errors)
            ? errors
                .EnumerateArray()
                .Select(e => e.TryGetProperty("extensions", out var ext) && ext.TryGetProperty("code", out var code) ? code.GetString() : null)
                .ToList()
            : [];
}
