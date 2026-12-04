using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ollo.Audio;
using Ollo.Summaries;
using Ollo.Tests.Fakes;
using Ollo.Trains.Health;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Ollo.Tests.IntegrationTests;

/// <summary>
/// <c>/mcp</c>: your meetings for AI apps, read-only, with the user key. The real host on a fresh SQLite file, speech
/// tools and the model faked; requests as an MCP client sends them (JSON-RPC over HTTP POST).
/// </summary>
[TestFixture]
public class McpTests
{
    private const string SyncKey = "test-sync-key-0123456789abcdef0123456789";
    private const string UserKey = "test-user-key-0123456789abcdef0123456789";

    private string _root = "";
    private FakeModel _model = new();
    private FakeTools _tools = new();
    private WebApplicationFactory<Program>? _app;

    [SetUp]
    public void Start()
    {
        _root = Path.Combine(Path.GetTempPath(), "ollo-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _model = new FakeModel();
        var model = _model;
        var tools = _tools = new FakeTools();
        _app = new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
            host.UseEnvironment("Production")
                .UseSetting("Ollo:DataRoot", _root)
                .UseSetting("Ollo:Keys:Sync", SyncKey)
                .UseSetting("Ollo:Keys:User", UserKey)
                .UseSetting("Ollo:DecisionModel", FakeModel.DecisionModel)
                .UseSetting("Ollo:EmbeddingModel", FakeModel.EmbeddingModel)
                .ConfigureServices(services =>
                {
                    services.Replace(ServiceDescriptor.Singleton<IToolRunner>(tools));
                    services.AddHttpClient<ModelClient>().ConfigurePrimaryHttpMessageHandler(() => model).SetHandlerLifetime(Timeout.InfiniteTimeSpan);
                    services.AddHttpClient(Ollo.Decisions.Deciders.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => model).SetHandlerLifetime(Timeout.InfiniteTimeSpan);
                })
        );
    }

    [TearDown]
    public async ValueTask Stop()
    {
        if (_app is not null)
            await _app.DisposeAsync().ConfigureAwait(false);
        _model.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    [Test]
    public async Task WithoutTheUserKey_NothingAnswers()
    {
        using (var none = await Send(Message("tools/list"), key: null).ConfigureAwait(false))
            Assert.That(none.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        using (var wrong = await Send(Message("tools/list"), key: "not-the-key-0123456789abcdef0123456789").ConfigureAwait(false))
            Assert.That(wrong.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        using (var sync = await Send(Message("tools/list"), SyncKey).ConfigureAwait(false))
            Assert.That(sync.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden), "the sync key can't read meetings");
        using (var other = await Send(Message("tools/list"), UserKey, origin: "https://elsewhere.example").ConfigureAwait(false))
            Assert.That(other.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden), "a page on another site gets nothing");
        using var client = Client(UserKey);
        using (var get = await client.GetAsync(new Uri("/mcp", UriKind.Relative)).ConfigureAwait(false))
            Assert.That(get.StatusCode, Is.EqualTo(HttpStatusCode.MethodNotAllowed), "no session, no stream");
        using (var discovery = await Client(key: null).GetAsync(new Uri("/.well-known/oauth-protected-resource/mcp", UriKind.Relative)).ConfigureAwait(false))
            Assert.That(discovery.StatusCode, Is.EqualTo(HttpStatusCode.NotFound), "no OAuth server, and not the page");
    }

    [Test]
    public async Task AClient_Initializes_AndListsTheReadOnlyTools()
    {
        var init = await Call(Message("initialize", new { protocolVersion = "2025-06-18", capabilities = new { }, clientInfo = new { name = "test", version = "1" } })).ConfigureAwait(false);
        var result = init.GetProperty("result");
        Assert.That(result.GetProperty("protocolVersion").GetString(), Is.EqualTo("2025-06-18"));
        Assert.That(result.GetProperty("serverInfo").GetProperty("name").GetString(), Is.EqualTo("ollo"));
        Assert.That(result.GetProperty("capabilities").GetProperty("tools").ValueKind, Is.EqualTo(JsonValueKind.Object));

        using (var initialized = await Send(new { jsonrpc = "2.0", method = "notifications/initialized" }, UserKey).ConfigureAwait(false))
            Assert.That(initialized.StatusCode, Is.EqualTo(HttpStatusCode.Accepted));

        var tools = (await Call(Message("tools/list")).ConfigureAwait(false)).GetProperty("result").GetProperty("tools").EnumerateArray().ToList();
        Assert.That(tools.Select(t => t.GetProperty("name").GetString()),
            Is.EquivalentTo(new[] { "search_meetings", "meetings_about", "get_meeting", "list_action_items", "list_projects", "recent_meetings" }));
        Assert.That(tools.TrueForAll(t => t.GetProperty("annotations").GetProperty("readOnlyHint").GetBoolean()), Is.True);

        var unknown = await Call(Message("resources/list")).ConfigureAwait(false);
        Assert.That(unknown.GetProperty("error").GetProperty("code").GetInt32(), Is.EqualTo(-32601));
        var noTool = await Call(Message("tools/call", new { name = "delete_meeting", arguments = new { } })).ConfigureAwait(false);
        Assert.That(noTool.GetProperty("error").GetProperty("code").GetInt32(), Is.EqualTo(-32602));
    }

    [Test]
    public async Task EachTool_ReadsTheMeetings_AsThePageShowsThem()
    {
        var project = await CreateProject("Launch").ConfigureAwait(false);
        var sha = await Summarized("kept", project).ConfigureAwait(false);
        await Do("nameSpeakers", $"{{ sha256: \"{sha}\", names: [{{ label: \"Speaker 1\", name: \"Dana\" }}] }}").ConfigureAwait(false);
        await Do("saveCorrections", "{ rules: [{ from: \"words\", to: \"phrases\" }], dismissed: [] }").ConfigureAwait(false);

        var found = await Tool("search_meetings", new { query = "phrases" }).ConfigureAwait(false);
        Assert.That(found.GetProperty("total").GetInt32(), Is.EqualTo(1));
        var hit = found.GetProperty("meetings")[0];
        Assert.That(hit.GetProperty("id").GetString(), Is.EqualTo(sha));
        Assert.That(hit.GetProperty("project").GetString(), Is.EqualTo("Launch"));
        var excerpt = hit.GetProperty("excerpts").EnumerateArray().First(e => string.Equals(e.GetProperty("where").GetString(), "transcript", StringComparison.Ordinal));
        Assert.That(excerpt.GetProperty("text").GetString(), Does.Contain("phrases in"), "the correction rules apply");

        var meeting = await Tool("get_meeting", new { id = sha[..10], include_transcript = true, transcript_limit = 1 }).ConfigureAwait(false);
        Assert.That(meeting.GetProperty("decisions")[0].GetProperty("text").GetString(), Is.EqualTo("Ship it"));
        var action = meeting.GetProperty("action_items")[0];
        Assert.That((action.GetProperty("owner").GetString(), action.GetProperty("text").GetString(), action.GetProperty("done").GetBoolean()),
            Is.EqualTo(("You", "Send the notes", false)));
        var transcript = meeting.GetProperty("transcript");
        Assert.That(transcript.GetProperty("lines").GetArrayLength(), Is.EqualTo(1));
        Assert.That(transcript.GetProperty("next_offset").GetInt32(), Is.EqualTo(1), "a page at a time");
        Assert.That(transcript.GetProperty("total_lines").GetInt32(), Is.GreaterThan(1));
        var speakers = await Lines(sha).ConfigureAwait(false);
        Assert.That(speakers, Does.Contain("Dana"), "speakers by the names you gave them");

        var items = await Tool("list_action_items", new { only_mine = true, project = "launch" }).ConfigureAwait(false);
        Assert.That(items.GetProperty("action_items")[0].GetProperty("task").GetString(), Is.EqualTo("Send the notes"));
        Assert.That(items.GetProperty("action_items")[0].GetProperty("meeting").GetProperty("id").GetString(), Is.EqualTo(sha));
        Assert.That((await Tool("list_action_items", new { owner = "Dana" }).ConfigureAwait(false)).GetProperty("total").GetInt32(), Is.Zero);

        var projects = await Tool("list_projects", new { }).ConfigureAwait(false);
        Assert.That(projects.GetProperty("projects")[0].GetProperty("name").GetString(), Is.EqualTo("Launch"));
        Assert.That(projects.GetProperty("projects")[0].GetProperty("meetings").GetInt32(), Is.EqualTo(1));

        var recent = await Tool("recent_meetings", new { limit = 5 }).ConfigureAwait(false);
        Assert.That(recent.GetProperty("meetings")[0].GetProperty("open_action_items").GetInt32(), Is.EqualTo(1));
        Assert.That(recent.GetProperty("meetings")[0].GetProperty("gist").GetString(), Does.StartWith("Notes"));
    }

    [Test]
    public async Task WhatYouDismissed_AndWhatYouDiscarded_NeverReachTheApp()
    {
        var kept = await Summarized("reviewed").ConfigureAwait(false);
        await Do("reviewItem", $"{{ sha256: \"{kept}\", kind: \"decision\", text: \"Ship it\", keep: false }}").ConfigureAwait(false);
        await Do("reviewItem", $"{{ sha256: \"{kept}\", kind: \"action\", text: \"Send the notes\", keep: false }}").ConfigureAwait(false);
        var gone = await Summarized("thrown-away").ConfigureAwait(false);
        await Do("discardMeeting", $"{{ sha256: \"{gone}\" }}").ConfigureAwait(false);

        var meeting = await Tool("get_meeting", new { id = kept }).ConfigureAwait(false);
        Assert.That(meeting.GetProperty("decisions").GetArrayLength(), Is.Zero);
        Assert.That(meeting.GetProperty("action_items").GetArrayLength(), Is.Zero);
        var dismissed = await Tool("search_meetings", new { query = "Ship it" }).ConfigureAwait(false);
        Assert.That(dismissed.GetProperty("meetings").GetRawText(), Does.Not.Contain("Ship it"), "a dismissed decision is never found");
        Assert.That((await Tool("list_action_items", new { }).ConfigureAwait(false)).GetProperty("total").GetInt32(), Is.Zero);

        var recent = await Tool("recent_meetings", new { }).ConfigureAwait(false);
        Assert.That(recent.GetProperty("meetings").EnumerateArray().Select(m => m.GetProperty("id").GetString()), Is.EqualTo(new[] { kept }));
        var search = await Tool("search_meetings", new { query = "words" }).ConfigureAwait(false);
        Assert.That(search.GetProperty("meetings").EnumerateArray().Select(m => m.GetProperty("id").GetString()), Is.EqualTo(new[] { kept }));
        var discarded = await Call(Message("tools/call", new { name = "get_meeting", arguments = new { id = gone } })).ConfigureAwait(false);
        Assert.That(discarded.GetProperty("result").GetProperty("isError").GetBoolean(), Is.True);
        Assert.That(discarded.GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString(), Does.Contain("No meeting"));
    }

    [Test]
    public async Task MeetingsAbout_AnIssue_GivesTheMeetingsThatNamedIt_WithWhatWasSaidAndDecidedThere()
    {
        _tools.Words = "let's look at TraxSharp/Ollo#42 first";
        var named = await Summarized("named").ConfigureAwait(false);
        _tools.Words = "nothing to do with it";
        await Summarized("unrelated").ConfigureAwait(false);

        var about = await Tool("meetings_about", new { @ref = "traxsharp/ollo#42" }).ConfigureAwait(false);
        Assert.That(about.GetProperty("total").GetInt32(), Is.EqualTo(1));
        var meeting = about.GetProperty("meetings")[0];
        Assert.That(meeting.GetProperty("id").GetString(), Is.EqualTo(named));
        Assert.That(meeting.GetProperty("refs")[0].GetString(), Is.EqualTo("TraxSharp/Ollo#42"));
        var mention = meeting.GetProperty("mentions")[0];
        Assert.That(mention.GetProperty("at").GetString(), Is.EqualTo("0:00"));
        Assert.That(mention.GetProperty("lines").EnumerateArray().Select(l => l.GetString()), Has.Some.Contains("TraxSharp/Ollo#42 first"));
        Assert.That(meeting.GetProperty("decisions")[0].GetProperty("text").GetString(), Is.EqualTo("Ship it"), "it cites the turn that named it");
        Assert.That(meeting.GetProperty("action_items")[0].GetProperty("owner").GetString(), Is.EqualTo("You"));

        var repository = await Tool("meetings_about", new { @ref = "https://github.com/TraxSharp/Ollo" }).ConfigureAwait(false);
        Assert.That(repository.GetProperty("total").GetInt32(), Is.EqualTo(1), "a repository: anything in it");
        var other = await Tool("meetings_about", new { @ref = "TraxSharp/Ollo#4" }).ConfigureAwait(false);
        Assert.That(other.GetProperty("total").GetInt32(), Is.Zero);
        Assert.That(other.GetProperty("note").GetString(), Does.Contain("summarized"));
        var bad = await Call(Message("tools/call", new { name = "meetings_about", arguments = new { @ref = "the pricing one" } })).ConfigureAwait(false);
        Assert.That(bad.GetProperty("result").GetProperty("isError").GetBoolean(), Is.True);

        var search = await Tool("search_meetings", new { query = "Ollo#42" }).ConfigureAwait(false);
        Assert.That(search.GetProperty("meetings")[0].GetProperty("id").GetString(), Is.EqualTo(named), "the meeting that named it first");
        Assert.That(search.GetProperty("meetings")[0].GetProperty("excerpts")[0].GetProperty("where").GetString(), Is.EqualTo("issue or pull request named"));
    }

    [Test]
    public async Task AWrongArgument_IsAToolError_ThatSaysWhy()
    {
        var bad = await Call(Message("tools/call", new { name = "recent_meetings", arguments = new { limit = 5000 } })).ConfigureAwait(false);
        Assert.That(bad.GetProperty("result").GetProperty("isError").GetBoolean(), Is.True);
        Assert.That(bad.GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString(), Does.Contain("limit"));
        var project = await Call(Message("tools/call", new { name = "list_action_items", arguments = new { project = "Nope" } })).ConfigureAwait(false);
        Assert.That(project.GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString(), Does.Contain("list_projects"));
    }

    private WebApplicationFactory<Program> App => _app ?? throw new InvalidOperationException("Not started.");

    private static object Message(string method, object? parameters = null) =>
        new { jsonrpc = "2.0", id = 1, method, @params = parameters ?? new { } };

    private HttpClient Client(string? key)
    {
        var client = App.CreateClient();
        if (key is not null)
            client.DefaultRequestHeaders.Add("X-Api-Key", key);
        return client;
    }

    private async Task<HttpResponseMessage> Send(object message, string? key, string? origin = null)
    {
        using var client = Client(key);
        if (origin is not null)
            client.DefaultRequestHeaders.Add("Origin", origin);
        return await client.PostAsJsonAsync(new Uri("/mcp", UriKind.Relative), message).ConfigureAwait(false);
    }

    private async Task<JsonElement> Call(object message)
    {
        using var response = await Send(message, UserKey).ConfigureAwait(false);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/json"));
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        return doc.RootElement.Clone();
    }

    /// <summary>A tool's answer, parsed from its one text content; the call must not be an error.</summary>
    private async Task<JsonElement> Tool(string name, object arguments)
    {
        var answer = await Call(Message("tools/call", new { name, arguments })).ConfigureAwait(false);
        var result = answer.GetProperty("result");
        var text = result.GetProperty("content")[0].GetProperty("text").GetString() ?? "";
        Assert.That(result.GetProperty("isError").GetBoolean(), Is.False, text);
        using var doc = JsonDocument.Parse(text);
        return doc.RootElement.Clone();
    }

    private async Task<string> Lines(string sha)
    {
        var all = await Tool("get_meeting", new { id = sha, include_transcript = true }).ConfigureAwait(false);
        return string.Join('\n', all.GetProperty("transcript").GetProperty("lines").EnumerateArray().Select(l => l.GetProperty("speaker").GetString()));
    }

    [Test]
    public async Task ALiveCardsPast_IsTheMeetingsThatNamedIt_LeavingOutAnotherKeepLocalProjects()
    {
        _tools.Words = "let's look at TraxSharp/Ollo#42 first";
        var open = await Summarized("named").ConfigureAwait(false);
        var project = await CreateProject("Private").ConfigureAwait(false);
        await Do("setKeepLocal", $"{{ key: \"{project}\", keepLocal: true }}").ConfigureAwait(false);
        var hidden = await Summarized("private", project).ConfigureAwait(false);

        var scope = App.Services.CreateAsyncScope();
        await using var _ = scope.ConfigureAwait(false);
        var past = scope.ServiceProvider.GetRequiredService<Ollo.Live.LivePast>();
        var elsewhere = await past.Load(project: null, CancellationToken.None).ConfigureAwait(false);
        var inside = await past.Load(project, CancellationToken.None).ConfigureAwait(false);

        var card = elsewhere["traxsharp/ollo#42"];
        Assert.That(card.Select(p => p.From.Sha256), Is.EqualTo(new[] { open }));
        Assert.That(card[0].Decisions, Is.EqualTo(new[] { "Ship it" }), "it cites the turn that named it");
        Assert.That(card[0].Actions.Select(a => a.Owner), Is.EqualTo(new[] { "You" }));
        Assert.That(inside["traxsharp/ollo#42"].Select(p => p.From.Sha256), Is.EquivalentTo(new[] { open, hidden }), "a recording of that project sees its own");
    }

    private async Task<string> Summarized(string content, string? project = null)
    {
        var sha = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)));
        await Do("announceMeeting", $"{{ fileName: \"{content}.m4a\", sizeBytes: {content.Length}, sha256: \"{sha}\" }}", SyncKey).ConfigureAwait(false);
        await File.WriteAllTextAsync(Path.Combine(_root, "intake", sha), content).ConfigureAwait(false);
        await Do("meetingArrived", $"{{ sha256: \"{sha}\" }}", SyncKey).ConfigureAwait(false);
        Assert.That(await WaitFor(sha, "Transcribed").ConfigureAwait(false), Is.EqualTo("Transcribed"));
        if (project is not null)
            await Do("editMeeting", $"{{ sha256: \"{sha}\", title: \"{content}\", projectKey: \"{project}\" }}").ConfigureAwait(false);
        await Health().ConfigureAwait(false);
        Assert.That(await WaitFor(sha, "Summarized").ConfigureAwait(false), Is.EqualTo("Summarized"));
        await Health().ConfigureAwait(false);
        return sha;
    }

    private async Task Health()
    {
        var scope = App.Services.CreateAsyncScope();
        await using var _ = scope.ConfigureAwait(false);
        await scope.ServiceProvider.GetRequiredService<IHealthTrain>().Run(new HealthInput()).ConfigureAwait(false);
    }

    private async Task<string> CreateProject(string name)
    {
        using var response = await Post($"mutation {{ dispatch {{ createProject(input: {{ name: \"{name}\" }}) {{ output {{ key problem }} }} }} }}", UserKey).ConfigureAwait(false);
        return response.RootElement.GetProperty("data").GetProperty("dispatch").GetProperty("createProject").GetProperty("output").GetProperty("key").GetString()
            ?? throw new AssertionException("no key");
    }

    private async Task<string?> WaitFor(string sha, string state)
    {
        string? now = null;
        for (var i = 0; i < 120 && !string.Equals(now, state, StringComparison.Ordinal); i++)
        {
            using var response = await Post("query { discover { meetings { timeline { meetings { sha256 state } } } } }", UserKey).ConfigureAwait(false);
            now = response.RootElement.GetProperty("data").GetProperty("discover").GetProperty("meetings").GetProperty("timeline").GetProperty("meetings").EnumerateArray()
                .Where(m => string.Equals(m.GetProperty("sha256").GetString(), sha, StringComparison.Ordinal))
                .Select(m => m.GetProperty("state").GetString())
                .FirstOrDefault();
            if (!string.Equals(now, state, StringComparison.Ordinal))
                await Task.Delay(250).ConfigureAwait(false);
        }
        return now;
    }

    private async Task Do(string name, string input, string key = UserKey)
    {
        using var response = await Post($"mutation {{ dispatch {{ {name}(input: {input}) {{ output {{ problem }} }} }} }}", key).ConfigureAwait(false);
        Assert.That(response.RootElement.TryGetProperty("errors", out _), Is.False, response.RootElement.ToString());
        var output = response.RootElement.GetProperty("data").GetProperty("dispatch").GetProperty(name).GetProperty("output");
        Assert.That(output.TryGetProperty("problem", out var problem) ? problem.GetString() : null, Is.Null, $"{name}: {output}");
    }

    private async Task<JsonDocument> Post(string query, string? apiKey)
    {
        using var client = Client(apiKey);
        var response = await client.PostAsJsonAsync(new Uri("/trax/graphql", UriKind.Relative), new { query }).ConfigureAwait(false);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
    }
}
