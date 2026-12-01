using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Ollo.Audio;
using Ollo.Live;
using Ollo.Tests.Fakes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Ollo.Tests.IntegrationTests;

/// <summary>
/// A live session dropped (after two quiet minutes) while a request still holds it takes no more audio: the piece is
/// answered NO_SESSION, and the freed voice detector is never fed.
/// </summary>
[TestFixture]
public class LiveDroppedTests
{
    private const string SyncKey = "test-sync-key-0123456789abcdef0123456789";
    private const string UserKey = "test-user-key-0123456789abcdef0123456789";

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

    [Test]
    public async Task ASessionDroppedMeanwhile_TakesNoMoreAudio()
    {
        var id = Guid.NewGuid().ToString();
        using (var started = await Post($"mutation {{ dispatch {{ startLive(input: {{ id: \"{id}\" }}) {{ output {{ state problem }} }} }} }}").ConfigureAwait(false))
            Assert.That(started.RootElement.GetProperty("data").GetProperty("dispatch").GetProperty("startLive").GetProperty("output").GetProperty("state").GetString(), Is.EqualTo("Live"));
        var session = App.Services.GetRequiredService<LiveSessions>().Find(LiveIds.Normal(id) ?? "") ?? throw new AssertionException("no session");

        // What the engine's housekeeping does to a quiet session, here while it is still found.
        session.Dispose();
        using var audio = await Audio(id).ConfigureAwait(false);

        Assert.That(audio.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        using var doc = JsonDocument.Parse(await audio.Content.ReadAsStringAsync().ConfigureAwait(false));
        Assert.That(doc.RootElement.GetProperty("problem").GetString(), Is.EqualTo("NO_SESSION"));
    }

    private WebApplicationFactory<Program> App => _app ?? throw new InvalidOperationException("Not started.");

    private async Task<HttpResponseMessage> Audio(string id)
    {
        var client = App.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", UserKey);
        using var content = new ByteArrayContent(new byte[16000 * 2 * 2]);
        return await client.PostAsync(new Uri($"/live/{id}/audio", UriKind.Relative), content).ConfigureAwait(false);
    }

    private async Task<JsonDocument> Post(string query)
    {
        var client = App.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", UserKey);
        var response = await client.PostAsJsonAsync("/trax/graphql", new { query }).ConfigureAwait(false);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
    }
}
