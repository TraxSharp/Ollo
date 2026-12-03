using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Ollo.Audio;
using Ollo.Live;
using Ollo.Summaries;
using Ollo.Tests.Fakes;
using Ollo.Trains.Health;

namespace Ollo.Tests.IntegrationTests;

/// <summary>
/// The real host for the live agenda's tests: the fake model as the chat model and, unless asked otherwise, the
/// decision model; live ticks every second; and what the tests need around a live session (a project with a summarized
/// meeting, lines heard without audio, the agenda read the way the page reads it).
/// </summary>
public sealed class LiveHost : IAsyncDisposable
{
    public const string SyncKey = "test-sync-key-0123456789abcdef0123456789";
    public const string UserKey = "test-user-key-0123456789abcdef0123456789";

    private readonly string _root;
    private readonly WebApplicationFactory<Program> _app;

    /// <param name="decisionModel">The fake System One decision model answers; false: the chat model does.</param>
    /// <param name="decisionChatModel">Without <paramref name="decisionModel"/>: the decision chat model's name, if any.</param>
    /// <param name="source">One more context source, beside GitHub (not set up here).</param>
    public LiveHost(bool decisionModel = true, string? decisionChatModel = null, Ollo.Context.IContextSource? source = null)
    {
        _root = Path.Combine(Path.GetTempPath(), "ollo-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        var model = Model = new FakeModel { AnswersChatDecisions = !decisionModel };
        var tools = new FakeTools();
        _app = new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
            host.UseEnvironment("Production")
                .UseSetting("Ollo:DataRoot", _root)
                .UseSetting("Ollo:Keys:Sync", SyncKey)
                .UseSetting("Ollo:Keys:User", UserKey)
                .UseSetting("Ollo:DecisionModel", decisionModel ? FakeModel.DecisionModel : "")
                .UseSetting("Ollo:DecisionChatModel", decisionChatModel ?? "")
                .UseSetting("Ollo:LiveTagEvery", "00:00:01")
                .UseSetting("Ollo:LiveGistEvery", "00:00:00")
                .ConfigureServices(services =>
                {
                    services.Replace(ServiceDescriptor.Singleton<IToolRunner>(tools));
                    if (source is not null)
                        services.AddSingleton(source);
                    services.AddHttpClient<ModelClient>().ConfigurePrimaryHttpMessageHandler(() => model).SetHandlerLifetime(Timeout.InfiniteTimeSpan);
                    services.AddHttpClient(Ollo.Decisions.Deciders.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => model).SetHandlerLifetime(Timeout.InfiniteTimeSpan);
                })
        );
    }

    public FakeModel Model { get; }

    public IServiceProvider Services => _app.Services;

    public HttpClient Client(string? key = UserKey)
    {
        var client = _app.CreateClient();
        if (key is not null)
            client.DefaultRequestHeaders.Add("X-Api-Key", key);
        return client;
    }

    /// <summary>Runs the health train once, as every 30 s: the model link is Available, so live ticks ask.</summary>
    public async Task Health()
    {
        var scope = Services.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
            await scope.ServiceProvider.GetRequiredService<IHealthTrain>().Run(new HealthInput()).ConfigureAwait(false);
    }

    /// <summary>A project with one summarized meeting: the fake model's notes (decision "Ship it", action "You: Send the notes").</summary>
    public async Task<string> ProjectWithAMeeting(string name)
    {
        var project = await CreateProject(name).ConfigureAwait(false);
        var sha = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(name)));
        await Do("announceMeeting", $"{{ fileName: \"{name}.m4a\", sizeBytes: {name.Length}, sha256: \"{sha}\" }}", SyncKey).ConfigureAwait(false);
        Directory.CreateDirectory(Path.Combine(_root, "intake"));
        await File.WriteAllTextAsync(Path.Combine(_root, "intake", sha), name).ConfigureAwait(false);
        await Do("meetingArrived", $"{{ sha256: \"{sha}\" }}", SyncKey).ConfigureAwait(false);
        await WaitFor(sha, "Transcribed").ConfigureAwait(false);
        await Do("editMeeting", $"{{ sha256: \"{sha}\", projectKey: \"{project}\" }}", UserKey).ConfigureAwait(false);
        await Health().ConfigureAwait(false);
        await WaitFor(sha, "Summarized").ConfigureAwait(false);
        await Health().ConfigureAwait(false); // the summary has let go of the model
        return project;
    }

    /// <summary>A new project, by its name; answers its key.</summary>
    public async Task<string> CreateProject(string name)
    {
        using var created = await Post($"mutation {{ dispatch {{ createProject(input: {{ name: \"{name}\" }}) {{ output {{ key problem }} }} }} }}").ConfigureAwait(false);
        return created.RootElement.GetProperty("data").GetProperty("dispatch").GetProperty("createProject").GetProperty("output").GetProperty("key").GetString()
            ?? throw new AssertionException("no project key");
    }

    /// <summary>
    /// A meeting being summarized, its summary held at the chat model (so the model link stays Busy) until the answer
    /// is set.
    /// </summary>
    public async Task<TaskCompletionSource> SummaryRunning(string name)
    {
        var answering = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Model.Hold = answering.Task;
        var sha = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(name)));
        await Do("announceMeeting", $"{{ fileName: \"{name}.m4a\", sizeBytes: {name.Length}, sha256: \"{sha}\" }}", SyncKey).ConfigureAwait(false);
        Directory.CreateDirectory(Path.Combine(_root, "intake"));
        await File.WriteAllTextAsync(Path.Combine(_root, "intake", sha), name).ConfigureAwait(false);
        await Do("meetingArrived", $"{{ sha256: \"{sha}\" }}", SyncKey).ConfigureAwait(false);
        await WaitFor(sha, "Transcribed").ConfigureAwait(false);
        await Health().ConfigureAwait(false);
        await WaitFor(sha, "Summarizing").ConfigureAwait(false);
        return answering;
    }

    /// <summary>Opens a live session as the page's Record does; answers its id and the session.</summary>
    public async Task<(string Id, LiveSession Session)> Record()
    {
        var id = Guid.NewGuid().ToString("N");
        await Do("startLive", $"{{ id: \"{id}\" }}", UserKey).ConfigureAwait(false);
        return (id, Services.GetRequiredService<LiveSessions>().Find(id) ?? throw new AssertionException("no session"));
    }

    /// <summary>POST /live/{id}/agenda with this body; answers the status and the agenda.</summary>
    public async Task<(int Status, JsonElement Answer)> Set(string id, object body)
    {
        using var response = await Client().PostAsJsonAsync($"/live/{id}/agenda", body).ConfigureAwait(false);
        return ((int)response.StatusCode, await Json(response).ConfigureAwait(false));
    }

    public async Task<(int Status, JsonElement Answer)> Send(string path)
    {
        using var content = new StringContent("");
        using var response = await Client().PostAsync(new Uri(path, UriKind.Relative), content).ConfigureAwait(false);
        return ((int)response.StatusCode, await Json(response).ConfigureAwait(false));
    }

    /// <summary>The agenda, as GET /live/{id}/lines answers it.</summary>
    public async Task<JsonElement> Agenda(string id)
    {
        using var response = await Client().GetAsync(new Uri($"/live/{id}/lines", UriKind.Relative)).ConfigureAwait(false);
        return (await Json(response).ConfigureAwait(false)).GetProperty("agenda");
    }

    /// <summary>Reads the agenda until <paramref name="done"/> holds (live ticks run every second), for up to 20 s.</summary>
    public async Task<JsonElement> Until(string id, Func<JsonElement, bool> done)
    {
        var agenda = await Agenda(id).ConfigureAwait(false);
        for (var i = 0; i < 80 && !done(agenda); i++)
        {
            await Task.Delay(250).ConfigureAwait(false);
            agenda = await Agenda(id).ConfigureAwait(false);
        }
        Assert.That(done(agenda), Is.True, agenda.ToString());
        return agenda;
    }

    /// <summary>Lines heard, as the live engine adds them once decoded: (speaker, text), 5 seconds each from <paramref name="at"/>.</summary>
    public static double Say(LiveSession session, double at, params (string Speaker, string Text)[] lines)
    {
        foreach (var (speaker, text) in lines)
        {
            session.Heard(speaker, at, at + 5, text);
            at += 5;
        }
        return at;
    }

    public async Task<long> Count(string sql)
    {
        var db = new SqliteConnection($"Data Source={Path.Combine(_root, "meetings.db")};Mode=ReadOnly;Pooling=False");
        await using (db.ConfigureAwait(false))
        {
            await db.OpenAsync().ConfigureAwait(false);
            var command = db.CreateCommand();
            await using (command.ConfigureAwait(false))
            {
                command.CommandText = sql;
                return Convert.ToInt64(await command.ExecuteScalarAsync().ConfigureAwait(false), System.Globalization.CultureInfo.InvariantCulture);
            }
        }
    }

    public async Task<IReadOnlyList<string>> Strings(string sql)
    {
        var db = new SqliteConnection($"Data Source={Path.Combine(_root, "meetings.db")};Mode=ReadOnly;Pooling=False");
        await using (db.ConfigureAwait(false))
        {
            await db.OpenAsync().ConfigureAwait(false);
            var command = db.CreateCommand();
            await using (command.ConfigureAwait(false))
            {
                command.CommandText = sql;
                var reader = await command.ExecuteReaderAsync().ConfigureAwait(false);
                await using (reader.ConfigureAwait(false))
                {
                    var values = new List<string>();
                    while (await reader.ReadAsync().ConfigureAwait(false))
                        values.Add(Convert.ToString(reader.GetValue(0), System.Globalization.CultureInfo.InvariantCulture) ?? "");
                    return values;
                }
            }
        }
    }

    public async Task<(string? State, string? Problem)> Do(string name, string input, string key)
    {
        using var response = await Post($"mutation {{ dispatch {{ {name}(input: {input}) {{ output {{ state problem }} }} }} }}", key).ConfigureAwait(false);
        Assert.That(response.RootElement.TryGetProperty("errors", out _), Is.False, response.RootElement.ToString());
        var output = response.RootElement.GetProperty("data").GetProperty("dispatch").GetProperty(name).GetProperty("output");
        return (Str(output, "state"), Str(output, "problem"));
    }

    private async Task WaitFor(string sha, string state)
    {
        string? now = null;
        for (var i = 0; i < 120 && !string.Equals(now, state, StringComparison.Ordinal); i++)
        {
            using var response = await Post("query { discover { meetings { timeline { meetings { sha256 state } } } } }").ConfigureAwait(false);
            now = response.RootElement.GetProperty("data").GetProperty("discover").GetProperty("meetings").GetProperty("timeline").GetProperty("meetings")
                .EnumerateArray().Where(m => string.Equals(m.GetProperty("sha256").GetString(), sha, StringComparison.Ordinal))
                .Select(m => m.GetProperty("state").GetString()).FirstOrDefault();
            if (!string.Equals(now, state, StringComparison.Ordinal))
                await Task.Delay(250).ConfigureAwait(false);
        }
        Assert.That(now, Is.EqualTo(state));
    }

    private async Task<JsonDocument> Post(string query, string key = UserKey)
    {
        using var response = await Client(key).PostAsJsonAsync("/trax/graphql", new { query }).ConfigureAwait(false);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
    }

    private static async Task<JsonElement> Json(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        using var doc = JsonDocument.Parse(text.Length == 0 ? "{}" : text);
        return doc.RootElement.Clone();
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync().ConfigureAwait(false);
        SqliteConnection.ClearAllPools();
        Model.Dispose();
        Directory.Delete(_root, recursive: true);
    }
}
