using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Ollo.Audio;
using Ollo.Cloud;
using Ollo.Live;
using Ollo.Summaries;
using Ollo.Tests.Fakes;
using Ollo.Trains.Health;

namespace Ollo.Tests.IntegrationTests;

/// <summary>
/// The real host with the opt-in cloud model on: <see cref="Local"/> is the model server on this Mac (chat model, which
/// also answers the typed questions), <see cref="Cloud"/> the provider (Anthropic's API, or an OpenAI-compatible one).
/// Every log line is kept in <see cref="Logs"/>. Live ticks run every second.
/// </summary>
public sealed class CloudHost : IAsyncDisposable
{
    public const string SyncKey = "test-sync-key-0123456789abcdef0123456789";
    public const string UserKey = "test-user-key-0123456789abcdef0123456789";

    /// <summary>The cloud API key: it must never appear in a log line, an answer or a URL.</summary>
    public const string CloudKey = "sk-cloud-SECRET-4d1f9a7c2b8e6d0f3a5c7e9b1d3f5a7c";

    private readonly string _root;
    private readonly WebApplicationFactory<Program> _app;

    public CloudHost(bool anthropic = true, bool localEmbeddings = false)
    {
        _root = Path.Combine(Path.GetTempPath(), "ollo-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        var local = Local = new FakeModel { AnswersChatDecisions = true };
        var cloud = Cloud = new FakeCloud(anthropic) { Key = CloudKey };
        var logs = Logs = new LogLines();
        var tools = new FakeTools();
        _app = new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
            host.UseEnvironment("Production")
                .UseSetting("Ollo:DataRoot", _root)
                .UseSetting("Ollo:Keys:Sync", SyncKey)
                .UseSetting("Ollo:Keys:User", UserKey)
                .UseSetting("Ollo:DecisionModel", "")
                .UseSetting("Ollo:EmbeddingModel", localEmbeddings ? FakeModel.EmbeddingModel : "")
                .UseSetting("Ollo:LiveTagEvery", "00:00:01")
                .UseSetting("Ollo:LiveGistEvery", "00:00:00")
                .UseSetting("Ollo:Cloud:Provider", anthropic ? "anthropic" : "openai")
                .UseSetting("Ollo:Cloud:Consent", "2026-12-02")
                .UseSetting("Ollo:Cloud:ApiKey", CloudKey)
                .UseSetting("Logging:LogLevel:Default", "Trace")
                .ConfigureLogging(l => l.AddProvider(logs))
                .ConfigureServices(services =>
                {
                    services.Replace(ServiceDescriptor.Singleton<IToolRunner>(tools));
                    services.AddHttpClient<ModelClient>().ConfigurePrimaryHttpMessageHandler(() => local).SetHandlerLifetime(Timeout.InfiniteTimeSpan);
                    services.AddHttpClient(Ollo.Decisions.Deciders.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => local).SetHandlerLifetime(Timeout.InfiniteTimeSpan);
                    services.AddHttpClient<CloudModel>().ConfigurePrimaryHttpMessageHandler(() => cloud).SetHandlerLifetime(Timeout.InfiniteTimeSpan);
                })
        );
    }

    public FakeModel Local { get; }

    public FakeCloud Cloud { get; }

    public LogLines Logs { get; }

    public IServiceProvider Services => _app.Services;

    /// <summary>Runs the health train once, as every 30 s: checks both models, and starts a waiting summary.</summary>
    public async Task<HealthOutput> Health()
    {
        var scope = Services.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
            return await scope.ServiceProvider.GetRequiredService<IHealthTrain>().Run(new HealthInput()).ConfigureAwait(false);
    }

    public async Task<string> Project(string name, bool keepLocal)
    {
        using var created = await Post($"mutation {{ dispatch {{ createProject(input: {{ name: \"{name}\" }}) {{ output {{ key problem }} }} }} }}").ConfigureAwait(false);
        var key = created.RootElement.GetProperty("data").GetProperty("dispatch").GetProperty("createProject").GetProperty("output").GetProperty("key").GetString()
            ?? throw new AssertionException("no project key");
        if (keepLocal)
            Assert.That((await Do("setKeepLocal", $"{{ key: \"{key}\", keepLocal: true }}", UserKey).ConfigureAwait(false)).Problem, Is.Null);
        return key;
    }

    /// <summary>A meeting transcribed (and filed under <paramref name="project"/>), waiting for its summary.</summary>
    public async Task<string> Transcribed(string content, string? project = null)
    {
        var sha = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)));
        await Do("announceMeeting", $"{{ fileName: \"{content}.m4a\", sizeBytes: {content.Length}, sha256: \"{sha}\" }}", SyncKey).ConfigureAwait(false);
        if (project is not null)
            Assert.That((await Do("editMeeting", $"{{ sha256: \"{sha}\", projectKey: \"{project}\" }}", UserKey).ConfigureAwait(false)).Problem, Is.Null);
        Directory.CreateDirectory(Path.Combine(_root, "intake"));
        await File.WriteAllTextAsync(Path.Combine(_root, "intake", sha), content).ConfigureAwait(false);
        await Do("meetingArrived", $"{{ sha256: \"{sha}\" }}", SyncKey).ConfigureAwait(false);
        Assert.That(await WaitFor(sha, "Transcribed").ConfigureAwait(false), Is.EqualTo("Transcribed"));
        return sha;
    }

    /// <summary>Runs the health train until the meeting is summarized (one summary at a time), for up to 30 s.</summary>
    public async Task Summarized(string sha)
    {
        for (var i = 0; i < 60 && !string.Equals(await StateOf(sha).ConfigureAwait(false), "Summarized", StringComparison.Ordinal); i++)
        {
            await Health().ConfigureAwait(false);
            await Task.Delay(500).ConfigureAwait(false);
        }
        Assert.That(await StateOf(sha).ConfigureAwait(false), Is.EqualTo("Summarized"));
    }

    public async Task<string?> WaitFor(string sha, string state)
    {
        string? now = null;
        for (var i = 0; i < 120 && !string.Equals(now, state, StringComparison.Ordinal); i++)
        {
            now = await StateOf(sha).ConfigureAwait(false);
            if (!string.Equals(now, state, StringComparison.Ordinal))
                await Task.Delay(250).ConfigureAwait(false);
        }
        return now;
    }

    public async Task<string?> StateOf(string sha)
    {
        var meetings = (await Timeline().ConfigureAwait(false)).GetProperty("meetings");
        return meetings.EnumerateArray().Where(m => string.Equals(m.GetProperty("sha256").GetString(), sha, StringComparison.Ordinal))
            .Select(m => m.GetProperty("state").GetString()).FirstOrDefault();
    }

    public async Task<JsonElement> Timeline()
    {
        using var response = await Post(
            "query { discover { meetings { timeline { model meetings { sha256 state projectKey } models { role name connected cloud provider } projects { key keepLocal } } } } }"
        ).ConfigureAwait(false);
        return response.RootElement.GetProperty("data").GetProperty("discover").GetProperty("meetings").GetProperty("timeline").Clone();
    }

    public async Task<JsonElement> Summary(string sha)
    {
        using var response = await Post($"query {{ discover {{ meetings {{ summary(input: {{ sha256: \"{sha}\" }}) {{ ready model where provider }} }} }} }}").ConfigureAwait(false);
        return response.RootElement.GetProperty("data").GetProperty("discover").GetProperty("meetings").GetProperty("summary").Clone();
    }

    public async Task<JsonElement> Ask(string question, string? project = null)
    {
        var scope = project is null ? "" : $", projectKey: \"{project}\"";
        using var response = await Post($"query {{ discover {{ meetings {{ ask(input: {{ question: \"{question}\"{scope} }}) {{ answer problem leftOut where provider }} }} }} }}").ConfigureAwait(false);
        return response.RootElement.GetProperty("data").GetProperty("discover").GetProperty("meetings").GetProperty("ask").Clone();
    }

    /// <summary>Opens a live session as the page's Record does, filed under <paramref name="project"/> (the Brief's).</summary>
    public async Task<LiveSession> Record(string? project)
    {
        var id = Guid.NewGuid().ToString("N");
        await Do("startLive", $"{{ id: \"{id}\" }}", UserKey).ConfigureAwait(false);
        if (project is not null)
        {
            using var client = Client();
            using var set = await client.PostAsJsonAsync($"/live/{id}/agenda", new { projectKey = project }).ConfigureAwait(false);
            Assert.That((int)set.StatusCode, Is.EqualTo(200));
        }
        return Services.GetRequiredService<LiveSessions>().Find(id) ?? throw new AssertionException("no session");
    }

    public async Task<(string? State, string? Problem)> Do(string name, string input, string key)
    {
        using var response = await Post($"mutation {{ dispatch {{ {name}(input: {input}) {{ output {{ state problem }} }} }} }}", key).ConfigureAwait(false);
        Assert.That(response.RootElement.TryGetProperty("errors", out _), Is.False, response.RootElement.ToString());
        var output = response.RootElement.GetProperty("data").GetProperty("dispatch").GetProperty(name).GetProperty("output");
        return (Str(output, "state"), Str(output, "problem"));
    }

    public async Task<JsonDocument> Post(string query, string key = UserKey)
    {
        using var client = Client(key);
        using var response = await client.PostAsJsonAsync("/trax/graphql", new { query }).ConfigureAwait(false);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
    }

    public HttpClient Client(string key = UserKey)
    {
        var client = _app.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", key);
        return client;
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync().ConfigureAwait(false);
        Local.Dispose();
        Cloud.Dispose();
        Logs.Dispose();
        Directory.Delete(_root, recursive: true);
    }
}
