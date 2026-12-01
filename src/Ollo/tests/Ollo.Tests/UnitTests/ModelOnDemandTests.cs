using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Ollo.Audio;
using Ollo.Summaries;
using Microsoft.Extensions.Options;

namespace Ollo.Tests.UnitTests;

/// <summary>
/// Loading the model only while it's needed: a stand-in LM Studio answers its own API (/api/v1/models, load, unload).
/// The model is loaded once, with the room asked for, and unloaded only when the app loaded it and it has been idle.
/// </summary>
[TestFixture]
public class ModelOnDemandTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }

    /// <summary>LM Studio with one downloaded model, loaded or not; it keeps every load and unload asked of it.</summary>
    private sealed class Studio(bool loaded) : HttpMessageHandler
    {
        public bool Loaded { get; private set; } = loaded;
        public List<string> Asked { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri?.AbsolutePath ?? "";
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (request.Method == HttpMethod.Post)
                Asked.Add($"{path} {body}");
            if (string.Equals(path, "/api/v1/models/load", StringComparison.Ordinal))
                Loaded = true;
            if (string.Equals(path, "/api/v1/models/unload", StringComparison.Ordinal))
                Loaded = false;
            var json = path switch
            {
                "/api/v1/models" => $$"""{"models":[{"key":"qwen/qwen3.6-35b-a3b","loaded_instances":{{(Loaded ? """[{"id":"qwen/qwen3.6-35b-a3b"}]""" : "[]")}}}]}""",
                "/v1/chat/completions" => """{"choices":[{"message":{"content":"{\"ok\":true}"},"finish_reason":"stop"}]}""",
                _ => "{}",
            };
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }
    }

    private sealed record Answer(bool Ok);

    private static (ModelClient Client, ModelLoading Loading) Client(Studio studio, Clock clock, bool onDemand = true)
    {
        var options = Options.Create(new OlloOptions { ModelUrl = "http://studio/v1", Model = "qwen3.6-35b-a3b", ModelOnDemand = onDemand, ModelContext = 32_768 });
        var loading = new ModelLoading();
        return (new ModelClient(new HttpClient(studio) { BaseAddress = new Uri("http://studio/v1/") }, options, loading, clock), loading);
    }

    [Test]
    public async Task AnUnloadedModel_IsLoadedWithTheRoomAskedFor_ThenUnloadedOnceIdle()
    {
        var studio = new Studio(loaded: false);
        var clock = new Clock();
        var (client, _) = Client(studio, clock);

        Assert.That(await client.Downloaded(CancellationToken.None).ConfigureAwait(false), Is.True, "downloaded counts as available");
        var answer = await client.Ask<Answer>("system", "user", new JsonObject(), 100, CancellationToken.None).ConfigureAwait(false);
        Assert.That(answer.Ok, Is.True);
        Assert.That(studio.Asked[0], Does.StartWith("/api/v1/models/load").And.Contain("\"context_length\":32768").And.Contain("qwen/qwen3.6-35b-a3b"));

        clock.Now += TimeSpan.FromMinutes(5);
        Assert.That(await client.UnloadIfIdle(CancellationToken.None).ConfigureAwait(false), Is.False, "used five minutes ago");
        clock.Now += TimeSpan.FromMinutes(6);
        Assert.That(await client.UnloadIfIdle(CancellationToken.None).ConfigureAwait(false), Is.True);
        Assert.That(studio.Loaded, Is.False);
    }

    [Test]
    public async Task AModelYouLoaded_IsNeverUnloaded()
    {
        var studio = new Studio(loaded: true);
        var clock = new Clock();
        var (client, _) = Client(studio, clock);

        await client.Ask<Answer>("system", "user", new JsonObject(), 100, CancellationToken.None).ConfigureAwait(false);
        clock.Now += TimeSpan.FromHours(2);

        Assert.That(await client.UnloadIfIdle(CancellationToken.None).ConfigureAwait(false), Is.False);
        Assert.That(studio.Asked.Where(a => a.StartsWith("/api/v1/models/", StringComparison.Ordinal)), Is.Empty, "nothing loaded or unloaded");
    }

    [Test]
    public async Task Off_TheModelIsLeftAsItIs()
    {
        var studio = new Studio(loaded: false);
        var (client, _) = Client(studio, new Clock(), onDemand: false);

        await client.Ask<Answer>("system", "user", new JsonObject(), 100, CancellationToken.None).ConfigureAwait(false);

        Assert.That(studio.Asked.Where(a => a.StartsWith("/api/v1/models/", StringComparison.Ordinal)), Is.Empty);
        Assert.That(await client.Downloaded(CancellationToken.None).ConfigureAwait(false), Is.False);
    }
}
