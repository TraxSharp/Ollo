using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ollo.Audio;
using Ollo.Summaries;
using Ollo.Tests.Fakes;
using Ollo.Trains.Health;
using Ollo.Trains.Notes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Ollo.Tests.IntegrationTests;

/// <summary>
/// Meeting types: your own types are saved in Settings; a project's type shapes its meetings' summaries unless a meeting
/// has its own; changing a summarized meeting's type and summarizing it again gives the new type's sections; the
/// sections reach the note, and come back with it.
/// </summary>
[TestFixture]
public class MeetingTypesTests
{
    private const string SyncKey = "test-sync-key-0123456789abcdef0123456789";
    private const string UserKey = "test-user-key-0123456789abcdef0123456789";

    private string _root = "";
    private FakeModel _model = new();
    private WebApplicationFactory<Program>? _app;

    private void Start(string? root = null)
    {
        _root = root ?? Path.Combine(Path.GetTempPath(), "ollo-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _model = new FakeModel();
        var model = _model;
        var tools = new FakeTools();
        _app = new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
            host.UseEnvironment("Production")
                .UseSetting("Ollo:DataRoot", _root)
                .UseSetting("Ollo:Keys:Sync", SyncKey)
                .UseSetting("Ollo:Keys:User", UserKey)
                .UseSetting("Ollo:DecisionModel", FakeModel.DecisionModel)
                .UseSetting("Ollo:ModelIdleMinutes", "0")
                .ConfigureServices(services =>
                {
                    services.Replace(ServiceDescriptor.Singleton<IToolRunner>(tools));
                    services.AddHttpClient<ModelClient>().ConfigurePrimaryHttpMessageHandler(() => model).SetHandlerLifetime(Timeout.InfiniteTimeSpan);
                    services.AddHttpClient(Ollo.Decisions.Deciders.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => model).SetHandlerLifetime(Timeout.InfiniteTimeSpan);
                })
        );
    }

    private async ValueTask StopApp()
    {
        if (_app is not null)
            await _app.DisposeAsync().ConfigureAwait(false);
        _app = null;
        _model.Dispose();
    }

    [TearDown]
    public async ValueTask Stop()
    {
        await StopApp().ConfigureAwait(false);
        Directory.Delete(_root, recursive: true);
    }

    [Test]
    public async Task YourTypes_AreSaved_Listed_AndKeepTheirKeys()
    {
        Start();
        const string Board = "{ name: \"Board review\", sections: [{ name: \"Votes\", instruction: \"how each member voted\" }, { name: \"\", instruction: \"\" }] }";

        Assert.That(await Do("saveMeetingTypes", $"{{ types: [{Board}] }}").ConfigureAwait(false), Is.EqualTo(("Active", (string?)null)));

        var types = await Types().ConfigureAwait(false);
        Assert.That(types.Select(t => t.GetProperty("key").GetString()), Is.EqualTo(new[] { "general", "one-on-one", "standup", "interview", "customer-call", "planning", "retro", "my-board-review" }));
        var board = types[^1];
        Assert.That(board.GetProperty("builtIn").GetBoolean(), Is.False);
        Assert.That(board.GetProperty("sections").GetArrayLength(), Is.EqualTo(1), "an empty section is dropped");

        // Renamed, it keeps its key; a second type gets its own.
        Assert.That((await Do("saveMeetingTypes", "{ types: [{ key: \"my-board-review\", name: \"Board\", sections: [{ name: \"Votes\" }] }, { key: \"standup\", name: \"Board review\", sections: [{ name: \"Motions\" }] }] }").ConfigureAwait(false)).Problem, Is.Null);
        types = await Types().ConfigureAwait(false);
        Assert.That(types.Skip(7).Select(t => (t.GetProperty("key").GetString(), t.GetProperty("name").GetString())), Is.EqualTo(new[] { ("my-board-review", "Board"), ("my-board-review-2", "Board review") }));

        foreach (var (bad, problem) in new[]
                 {
                     ("{ name: \"Standup\", sections: [{ name: \"X\" }] }", "BAD_TYPE_NAME"),
                     ("{ name: \"Decisions\", sections: [{ name: \"X\" }] }", "BAD_TYPE_NAME"),
                     ("{ name: \"## Odd\", sections: [{ name: \"X\" }] }", "BAD_TYPE_NAME"),
                     ("{ name: \"Empty\", sections: [] }", "NO_SECTIONS"),
                     ("{ name: \"Twice\", sections: [{ name: \"X\" }, { name: \"x\" }] }", "BAD_SECTION"),
                 })
            Assert.That((await Do("saveMeetingTypes", $"{{ types: [{bad}] }}").ConfigureAwait(false)).Problem, Is.EqualTo(problem), bad);

        Assert.That((await Do("saveMeetingTypes", "{ types: [] }").ConfigureAwait(false)).Problem, Is.Null);
        Assert.That(await Types().ConfigureAwait(false), Has.Count.EqualTo(7), "deleted; the built-in ones stay");
    }

    [Test]
    public async Task AProjectsType_ShapesTheSummary_AndChangingTheMeetingsTypeThenSummarizingAgain_GivesTheNewSections()
    {
        Start();
        var project = await CreateProject("Team").ConfigureAwait(false);
        Assert.That(await Project("setProjectType", $"{{ key: \"{project}\", type: \"standup\" }}").ConfigureAwait(false), Is.Null);
        var sha = await Transcribed("standup").ConfigureAwait(false);
        await Do("editMeeting", $"{{ sha256: \"{sha}\", projectKey: \"{project}\" }}").ConfigureAwait(false);
        _model.Sections = JsonNode.Parse("""{ "Yesterday": ["Sam: shipped the form"], "Today": [], "Blockers": ["Dana: waiting on keys"] }""");

        await Health().ConfigureAwait(false);
        Assert.That(await WaitFor(sha, "Summarized").ConfigureAwait(false), Is.EqualTo("Summarized"));

        Assert.That(_model.Systems.First(), Does.Contain("Meeting type: Standup.").And.Contain("- Blockers:"));
        var summary = await Summary(sha).ConfigureAwait(false);
        Assert.That(summary.GetProperty("type").GetString(), Is.EqualTo("standup"));
        Assert.That(Sections(summary), Is.EqualTo(new[] { "Yesterday: Sam: shipped the form", "Blockers: Dana: waiting on keys" }));
        Assert.That(await File.ReadAllTextAsync(Path.Combine(_root, "summaries", sha + ".md")).ConfigureAwait(false), Does.Contain("## Blockers\n- Dana: waiting on keys"));

        // The meeting's own type wins over the project's, and filing it again doesn't clear it.
        Assert.That(await Do("setMeetingType", $"{{ sha256: \"{sha}\", type: \"interview\" }}").ConfigureAwait(false), Is.EqualTo(("Filed", (string?)null)));
        await Do("editMeeting", $"{{ sha256: \"{sha}\", title: \"Renamed\", projectKey: \"{project}\" }}").ConfigureAwait(false);
        var timeline = await Timeline().ConfigureAwait(false);
        Assert.That(timeline.GetProperty("meetings")[0].GetProperty("meetingType").GetString(), Is.EqualTo("interview"));
        Assert.That(timeline.GetProperty("projects")[0].GetProperty("meetingType").GetString(), Is.EqualTo("standup"));
        Assert.That((await Summary(sha).ConfigureAwait(false)).GetProperty("type").GetString(), Is.EqualTo("standup"), "the summary stays until it's made again");

        _model.Sections = JsonNode.Parse("""{ "Strengths": ["Clear about trade-offs"] }""");
        await Health().ConfigureAwait(false);
        Assert.That(await Do("summarizeMeeting", $"{{ sha256: \"{sha}\" }}").ConfigureAwait(false), Is.EqualTo(("Summarizing", (string?)null)));
        Assert.That(await WaitFor(sha, "Summarized").ConfigureAwait(false), Is.EqualTo("Summarized"));
        Assert.That(_model.Systems.Last(), Does.Contain("Meeting type: Interview."));
        var again = await Summary(sha).ConfigureAwait(false);
        Assert.That(again.GetProperty("type").GetString(), Is.EqualTo("interview"));
        Assert.That(Sections(again), Is.EqualTo(new[] { "Strengths: Clear about trade-offs" }));

        // Back to General: the prompt is the one there was before types.
        Assert.That(await Do("setMeetingType", $"{{ sha256: \"{sha}\", type: \"general\" }}").ConfigureAwait(false), Is.EqualTo(("Filed", (string?)null)));
        await Health().ConfigureAwait(false);
        Assert.That(await Do("summarizeMeeting", $"{{ sha256: \"{sha}\" }}").ConfigureAwait(false), Is.EqualTo(("Summarizing", (string?)null)));
        Assert.That(await WaitFor(sha, "Summarized").ConfigureAwait(false), Is.EqualTo("Summarized"));
        var general = await Summary(sha).ConfigureAwait(false);
        Assert.That(general.GetProperty("type").ValueKind, Is.EqualTo(JsonValueKind.Null));
        Assert.That(general.GetProperty("sections").GetArrayLength(), Is.Zero);
        Assert.That(_model.Systems.Last(), Is.EqualTo(NotesPrompt.System));
    }

    [Test]
    public async Task ChoosingAType_IsChecked()
    {
        Start();
        var sha = await Transcribed("checked").ConfigureAwait(false);
        var project = await CreateProject("Sales").ConfigureAwait(false);

        Assert.That((await Do("setMeetingType", $"{{ sha256: \"{sha}\", type: \"nope\" }}").ConfigureAwait(false)).Problem, Is.EqualTo("NO_TYPE"));
        Assert.That((await Do("setMeetingType", $"{{ sha256: \"{new string('1', 64)}\", type: \"standup\" }}").ConfigureAwait(false)).Problem, Is.EqualTo("NO_MEETING"));
        Assert.That(await Project("setProjectType", $"{{ key: \"{project}\", type: \"nope\" }}").ConfigureAwait(false), Is.EqualTo("NO_TYPE"));
        Assert.That(await Project("setProjectType", "{ key: \"x\", type: \"standup\" }").ConfigureAwait(false), Is.EqualTo("BAD_KEY"));

        Assert.That(await Project("setProjectType", $"{{ key: \"{project}\", type: \"general\" }}").ConfigureAwait(false), Is.Null);
        Assert.That((await Timeline().ConfigureAwait(false)).GetProperty("projects")[0].GetProperty("meetingType").ValueKind, Is.EqualTo(JsonValueKind.Null), "General is a project's default: kept as none");
        Assert.That((await Do("setMeetingType", $"{{ sha256: \"{sha}\", type: null }}").ConfigureAwait(false)).Problem, Is.Null);

        await Project("archiveProject", $"{{ key: \"{project}\", archived: true }}").ConfigureAwait(false);
        Assert.That(await Project("setProjectType", $"{{ key: \"{project}\", type: \"retro\" }}").ConfigureAwait(false), Is.EqualTo("NO_TRANSITION"), "not while archived");
    }

    [Test]
    public async Task ANoteOfAType_BringsTheMeetingBack_WithItsTypeAndSections()
    {
        Start();
        var sha = await Transcribed("retro").ConfigureAwait(false);
        await Do("setMeetingType", $"{{ sha256: \"{sha}\", type: \"retro\" }}").ConfigureAwait(false);
        _model.Sections = JsonNode.Parse("""{ "Went well": ["The demo"], "Ideas": ["Shorter standups"] }""");
        await Health().ConfigureAwait(false);
        await WaitFor(sha, "Summarized").ConfigureAwait(false);
        await Export().ConfigureAwait(false);
        var note = await File.ReadAllTextAsync(Path.Combine(_root, "notes", sha + ".md")).ConfigureAwait(false);
        Assert.That(note, Does.Contain("type: \"Retro\"").And.Contain("## Retro\n### Went well\n- The demo\n\n### Ideas\n- Shorter standups\n"));

        // A fresh copy of the app, with only the note.
        await StopApp().ConfigureAwait(false);
        Directory.Delete(_root, recursive: true);
        Start();
        Directory.CreateDirectory(Path.Combine(_root, "notes-in"));
        await File.WriteAllTextAsync(Path.Combine(_root, "notes-in", sha), note).ConfigureAwait(false);
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(note)));
        using (var imported = await Post($"mutation {{ dispatch {{ noteImported(input: {{ sha256: \"{sha}\", hash: \"{hash}\" }}) {{ output {{ problem }} }} }} }}", SyncKey).ConfigureAwait(false))
            Assert.That(ErrorCodes(imported), Is.Empty, imported.RootElement.ToString());
        Assert.That(await WaitFor(sha, "Summarized").ConfigureAwait(false), Is.EqualTo("Summarized"));

        var summary = await Summary(sha).ConfigureAwait(false);
        Assert.That(summary.GetProperty("type").GetString(), Is.EqualTo("retro"));
        Assert.That(Sections(summary), Is.EqualTo(new[] { "Went well: The demo", "Ideas: Shorter standups" }));
        Assert.That((await Timeline().ConfigureAwait(false)).GetProperty("meetings")[0].GetProperty("meetingType").GetString(), Is.EqualTo("retro"));
    }

    private static List<string> Sections(JsonElement summary) =>
        summary.GetProperty("sections").EnumerateArray()
            .SelectMany(s => s.GetProperty("items").EnumerateArray().Select(i => $"{s.GetProperty("name").GetString()}: {i.GetString()}"))
            .ToList();

    private WebApplicationFactory<Program> App => _app ?? throw new InvalidOperationException("Not started.");

    private async Task<List<JsonElement>> Types()
    {
        using var response = await Post("query { discover { app { meetingTypes { types { key name builtIn sections { name instruction } } } } } }", UserKey).ConfigureAwait(false);
        Assert.That(ErrorCodes(response), Is.Empty, response.RootElement.ToString());
        return response.RootElement.GetProperty("data").GetProperty("discover").GetProperty("app").GetProperty("meetingTypes").GetProperty("types")
            .EnumerateArray().Select(t => t.Clone()).ToList();
    }

    private async Task Health()
    {
        var scope = App.Services.CreateAsyncScope();
        await using var _ = scope.ConfigureAwait(false);
        await scope.ServiceProvider.GetRequiredService<IHealthTrain>().Run(new HealthInput()).ConfigureAwait(false);
    }

    private async Task Export()
    {
        var scope = App.Services.CreateAsyncScope();
        await using var _ = scope.ConfigureAwait(false);
        await scope.ServiceProvider.GetRequiredService<IExportNotesTrain>().Run(new ExportNotesInput()).ConfigureAwait(false);
    }

    private async Task<string> CreateProject(string name)
    {
        using var response = await Post($"mutation {{ dispatch {{ createProject(input: {{ name: \"{name}\" }}) {{ output {{ key problem }} }} }} }}", UserKey).ConfigureAwait(false);
        Assert.That(ErrorCodes(response), Is.Empty, response.RootElement.ToString());
        return response.RootElement.GetProperty("data").GetProperty("dispatch").GetProperty("createProject").GetProperty("output").GetProperty("key").GetString() ?? "";
    }

    /// <summary>A project mutation's problem, or null when it was applied.</summary>
    private async Task<string?> Project(string name, string input)
    {
        using var response = await Post($"mutation {{ dispatch {{ {name}(input: {input}) {{ output {{ key problem }} }} }} }}", UserKey).ConfigureAwait(false);
        Assert.That(ErrorCodes(response), Is.Empty, response.RootElement.ToString());
        return Str(response.RootElement.GetProperty("data").GetProperty("dispatch").GetProperty(name).GetProperty("output"), "problem");
    }

    private async Task<string> Transcribed(string content)
    {
        var sha = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)));
        Directory.CreateDirectory(Path.Combine(_root, "intake"));
        await Do("announceMeeting", $"{{ fileName: \"{content}.m4a\", sizeBytes: {content.Length}, sha256: \"{sha}\" }}", SyncKey).ConfigureAwait(false);
        await File.WriteAllTextAsync(Path.Combine(_root, "intake", sha), content).ConfigureAwait(false);
        await Do("meetingArrived", $"{{ sha256: \"{sha}\" }}", SyncKey).ConfigureAwait(false);
        Assert.That(await WaitFor(sha, "Transcribed").ConfigureAwait(false), Is.EqualTo("Transcribed"));
        return sha;
    }

    private async Task<string?> WaitFor(string sha, string state)
    {
        string? now = null;
        for (var i = 0; i < 120 && !string.Equals(now, state, StringComparison.Ordinal); i++)
        {
            now = (await Timeline().ConfigureAwait(false))
                .GetProperty("meetings")
                .EnumerateArray()
                .Where(m => string.Equals(m.GetProperty("sha256").GetString(), sha, StringComparison.Ordinal))
                .Select(m => m.GetProperty("state").GetString())
                .FirstOrDefault();
            if (!string.Equals(now, state, StringComparison.Ordinal))
                await Task.Delay(250).ConfigureAwait(false);
        }
        return now;
    }

    private async Task<JsonElement> Timeline()
    {
        using var response = await Post("query { discover { meetings { timeline { meetings { sha256 state meetingType } projects { key meetingType } } } } }", UserKey).ConfigureAwait(false);
        Assert.That(ErrorCodes(response), Is.Empty, response.RootElement.ToString());
        return response.RootElement.GetProperty("data").GetProperty("discover").GetProperty("meetings").GetProperty("timeline").Clone();
    }

    private async Task<JsonElement> Summary(string sha)
    {
        using var response = await Post($"query {{ discover {{ meetings {{ summary(input: {{ sha256: \"{sha}\" }}) {{ ready type typeName sections {{ name items }} }} }} }} }}", UserKey).ConfigureAwait(false);
        Assert.That(ErrorCodes(response), Is.Empty, response.RootElement.ToString());
        return response.RootElement.GetProperty("data").GetProperty("discover").GetProperty("meetings").GetProperty("summary").Clone();
    }

    private async Task<(string? State, string? Problem)> Do(string name, string input, string key = UserKey)
    {
        using var response = await Post($"mutation {{ dispatch {{ {name}(input: {input}) {{ output {{ state problem }} }} }} }}", key).ConfigureAwait(false);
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
