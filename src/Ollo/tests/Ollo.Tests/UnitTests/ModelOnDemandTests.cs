using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Ollo.Audio;
using Ollo.Summaries;
using Microsoft.Extensions.Logging.Abstractions;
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

    /// <summary>
    /// LM Studio with one downloaded model, loaded or not; it keeps every load and unload asked of it, and the key each
    /// request carried. A load or unload can be refused (<see cref="Refuse"/>), and a question held (<see cref="Hold"/>).
    /// </summary>
    private sealed class Studio(bool loaded) : HttpMessageHandler
    {
        public bool Loaded { get; set; } = loaded;
        public List<string> Asked { get; } = [];
        public List<string?> Keys { get; } = [];
        public HttpStatusCode? Refuse { get; set; }
        public Task? Hold { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri?.AbsolutePath ?? "";
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            lock (Asked)
            {
                Keys.Add(request.Headers.Authorization?.ToString());
                if (request.Method == HttpMethod.Post)
                    Asked.Add($"{path} {body}");
            }
            if (path.StartsWith("/api/v1/models/", StringComparison.Ordinal) && Refuse is { } refused)
                return new HttpResponseMessage(refused) { Content = new StringContent("""{"error":"no"}""", Encoding.UTF8, "application/json") };
            if (string.Equals(path, "/api/v1/models/load", StringComparison.Ordinal))
                Loaded = true;
            if (string.Equals(path, "/api/v1/models/unload", StringComparison.Ordinal))
                Loaded = false;
            if (string.Equals(path, "/v1/chat/completions", StringComparison.Ordinal) && Hold is { } hold)
                await hold.ConfigureAwait(false);
            var json = path switch
            {
                "/api/v1/models" => $$"""{"models":[{"key":"qwen/qwen3.6-35b-a3b","loaded_instances":{{(Loaded ? """[{"id":"qwen/qwen3.6-35b-a3b"}]""" : "[]")}}}]}""",
                "/v1/chat/completions" => """{"choices":[{"message":{"content":"{\"ok\":true}"},"finish_reason":"stop"}]}""",
                _ => "{}",
            };
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }

        public int Count(string path)
        {
            lock (Asked)
                return Asked.Count(a => a.StartsWith(path + " ", StringComparison.Ordinal));
        }
    }

    private sealed record Answer(bool Ok);

    private static (ModelClient Client, ModelLoading Loading) Client(Studio studio, Clock clock, bool onDemand = true, string? apiKey = null)
    {
        var options = Options.Create(new OlloOptions { ModelUrl = "http://studio/v1", Model = "qwen3.6-35b-a3b", ModelOnDemand = onDemand, ModelContext = 32_768, ModelApiKey = apiKey });
        var loading = new ModelLoading();
        var http = new HttpClient(studio) { BaseAddress = new Uri("http://studio/v1/") };
        return (new ModelClient(http, options, loading, clock, NullLogger<ModelClient>.Instance), loading);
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

    [Test]
    public async Task ASecondQuestion_DoesNotLoadTheModelAgain()
    {
        var studio = new Studio(loaded: false);
        var (client, _) = Client(studio, new Clock());

        await client.Ask<Answer>("system", "user", new JsonObject(), 100, CancellationToken.None).ConfigureAwait(false);
        await client.Ask<Answer>("system", "user", new JsonObject(), 100, CancellationToken.None).ConfigureAwait(false);

        Assert.That(studio.Count("/api/v1/models/load"), Is.EqualTo(1));
        Assert.That(studio.Count("/v1/chat/completions"), Is.EqualTo(2));
    }

    [Test]
    public async Task ALoadLMStudioRefuses_FailsTheQuestion_AndNothingIsOurs()
    {
        var studio = new Studio(loaded: false) { Refuse = HttpStatusCode.InternalServerError };
        var (client, loading) = Client(studio, new Clock());

        await Assert.ThatAsync(() => client.Ask<Answer>("system", "user", new JsonObject(), 100, CancellationToken.None), Throws.InstanceOf<HttpRequestException>())
            .ConfigureAwait(false);

        Assert.That(studio.Count("/v1/chat/completions"), Is.Zero, "never asked without the model");
        Assert.That(loading.Ours, Is.Null);
        Assert.That(loading.Asking, Is.Zero);
    }

    [Test]
    public async Task AnUnloadLMStudioRefuses_KeepsTheModelOurs_SoItIsUnloadedLater()
    {
        var studio = new Studio(loaded: false);
        var clock = new Clock();
        var (client, loading) = Client(studio, clock);
        await client.Ask<Answer>("system", "user", new JsonObject(), 100, CancellationToken.None).ConfigureAwait(false);
        clock.Now += TimeSpan.FromMinutes(11);

        studio.Refuse = HttpStatusCode.InternalServerError;
        Assert.That(await client.UnloadIfIdle(CancellationToken.None).ConfigureAwait(false), Is.False);
        Assert.That(loading.Ours, Is.Not.Null, "still loaded, still ours");

        studio.Refuse = null;
        Assert.That(await client.UnloadIfIdle(CancellationToken.None).ConfigureAwait(false), Is.True);
        Assert.That(studio.Loaded, Is.False);
        Assert.That(loading.Ours, Is.Null);
    }

    [Test]
    public async Task AModelUnloadedInLMStudio_IsNoLongerOurs()
    {
        var studio = new Studio(loaded: false);
        var clock = new Clock();
        var (client, loading) = Client(studio, clock);
        await client.Ask<Answer>("system", "user", new JsonObject(), 100, CancellationToken.None).ConfigureAwait(false);
        clock.Now += TimeSpan.FromMinutes(11);
        studio.Loaded = false;
        studio.Refuse = HttpStatusCode.NotFound;

        Assert.That(await client.UnloadIfIdle(CancellationToken.None).ConfigureAwait(false), Is.False);

        Assert.That(loading.Ours, Is.Null);
    }

    [Test]
    public async Task AQuestionStillBeingAnswered_KeepsTheModelLoaded()
    {
        var studio = new Studio(loaded: false);
        var clock = new Clock();
        var (client, _) = Client(studio, clock);
        await client.Ask<Answer>("system", "user", new JsonObject(), 100, CancellationToken.None).ConfigureAwait(false);
        clock.Now += TimeSpan.FromMinutes(9);
        var answering = new TaskCompletionSource();
        studio.Hold = answering.Task;

        var question = client.Ask<Answer>("system", "user", new JsonObject(), 100, CancellationToken.None);
        clock.Now += TimeSpan.FromMinutes(20);
        Assert.That(await client.UnloadIfIdle(CancellationToken.None).ConfigureAwait(false), Is.False, "a question is being answered");
        Assert.That(studio.Loaded, Is.True);

        answering.SetResult();
        Assert.That((await question.ConfigureAwait(false)).Ok, Is.True);
        Assert.That(await client.UnloadIfIdle(CancellationToken.None).ConfigureAwait(false), Is.False, "just used");
        clock.Now += TimeSpan.FromMinutes(11);
        Assert.That(await client.UnloadIfIdle(CancellationToken.None).ConfigureAwait(false), Is.True);
    }

    [Test]
    public async Task LMStudiosOwnCalls_CarryTheKey()
    {
        var studio = new Studio(loaded: false);
        var clock = new Clock();
        var (client, _) = Client(studio, clock, apiKey: "studio-token");

        Assert.That(await client.Downloaded(CancellationToken.None).ConfigureAwait(false), Is.True);
        await client.Ask<Answer>("system", "user", new JsonObject(), 100, CancellationToken.None).ConfigureAwait(false);
        clock.Now += TimeSpan.FromMinutes(11);
        Assert.That(await client.UnloadIfIdle(CancellationToken.None).ConfigureAwait(false), Is.True);

        Assert.That(studio.Count("/api/v1/models/load"), Is.EqualTo(1));
        Assert.That(studio.Keys, Is.All.EqualTo("Bearer studio-token"));
    }
}
