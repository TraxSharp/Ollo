using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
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
/// The page's tools around a meeting: naming its speakers, asking questions across meetings, the settings it runs with,
/// and playing back a kept recording. The real host on a fresh SQLite file, speech tools and the model faked.
/// </summary>
[TestFixture]
public class MeetingToolsTests
{
    private const string SyncKey = "test-sync-key-0123456789abcdef0123456789";
    private const string UserKey = "test-user-key-0123456789abcdef0123456789";

    private string _root = "";
    private FakeModel _model = new();
    private WebApplicationFactory<Program>? _app;

    private void Start(bool keepAudio = false)
    {
        _root = Path.Combine(Path.GetTempPath(), "ollo-tests-" + Guid.NewGuid().ToString("N"));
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
                .UseSetting("Ollo:EmbeddingModel", FakeModel.EmbeddingModel)
                .UseSetting("Ollo:KeepAudio", keepAudio ? "true" : "false")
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
    public async Task NamedSpeakers_AreOnTheTimeline_InTheNote_AndInTheNextSummary()
    {
        Start();
        var sha = await Transcribed("names").ConfigureAwait(false);

        var named = await Do("nameSpeakers", $"{{ sha256: \"{sha}\", names: [{{ label: \"Speaker 1\", name: \" Dana \" }}, {{ label: \"Speaker 2\", name: \"\" }}] }}", UserKey)
            .ConfigureAwait(false);

        Assert.That(named, Is.EqualTo(("Filed", (string?)null)));
        using (var response = await Post("query { discover { meetings { timeline { meetings { sha256 speakerNames { label name } } } } } }", UserKey).ConfigureAwait(false))
        {
            var names = Data(response).GetProperty("meetings").GetProperty("timeline").GetProperty("meetings")[0].GetProperty("speakerNames");
            Assert.That(names.GetArrayLength(), Is.EqualTo(1), "a blank name is no name");
            Assert.That(names[0].GetProperty("label").GetString(), Is.EqualTo("Speaker 1"));
            Assert.That(names[0].GetProperty("name").GetString(), Is.EqualTo("Dana"));
        }

        await Health().ConfigureAwait(false);
        Assert.That(await WaitFor(sha, "Summarized").ConfigureAwait(false), Is.EqualTo("Summarized"));
        Assert.That(_model.Prompts.Single(), Does.Contain("Dana:").And.Not.Contain("Speaker 1:"));

        await ExportNotes().ConfigureAwait(false);
        var note = await File.ReadAllTextAsync(Path.Combine(_root, "notes", sha + ".md")).ConfigureAwait(false);
        Assert.That(note, Does.Contain("**Dana** [").And.Contain("  - \"Dana\""));
    }

    [TestCase("Speaker 1", "Da*na", "BAD_SPEAKER", TestName = "A name with Markdown in it is refused")]
    [TestCase("Speaker 1", "This name is far too long to be anybody's name in a meeting transcript, really", "BAD_SPEAKER", TestName = "A name over 60 characters is refused")]
    public async Task ABadName_IsRefused(string label, string name, string problem)
    {
        Start();
        var sha = await Transcribed("bad-names").ConfigureAwait(false);

        var answer = await Do("nameSpeakers", $"{{ sha256: \"{sha}\", names: [{{ label: \"{label}\", name: \"{name}\" }}] }}", UserKey).ConfigureAwait(false);

        Assert.That(answer.Problem, Is.EqualTo(problem));
    }

    [Test]
    public async Task Notes_AtMoments_MergeWithoutDuplicates_AndLandInTheNote()
    {
        Start();
        var sha = await Transcribed("marks").ConfigureAwait(false);
        const string link = "https://github.com/acme/app/pull/12";

        var first = await Do("saveMarks", $"{{ sha256: \"{sha}\", merge: true, marks: [{{ at: 0.04, text: \" Working on {link} \" }}] }}", UserKey).ConfigureAwait(false);
        var again = await Do("saveMarks", $"{{ sha256: \"{sha}\", merge: true, marks: [{{ at: 0.0, text: \"Working on {link}\" }}, {{ at: 0.0, text: \"\" }}] }}", UserKey).ConfigureAwait(false);

        Assert.That(first, Is.EqualTo(("Filed", (string?)null)));
        Assert.That(again, Is.EqualTo(("Filed", (string?)null)));
        using (var response = await Post("query { discover { meetings { timeline { meetings { marks { at text } } } } } }", UserKey).ConfigureAwait(false))
        {
            var marks = Data(response).GetProperty("meetings").GetProperty("timeline").GetProperty("meetings")[0].GetProperty("marks");
            Assert.That(marks.GetArrayLength(), Is.EqualTo(1), "the same note sent twice (a retried upload) is kept once");
            Assert.That(marks[0].GetProperty("text").GetString(), Is.EqualTo($"Working on {link}"));
        }

        using (var search = await Post("query { discover { meetings { search(input: { text: \"acme\" }) { hits { where } } } } }", UserKey).ConfigureAwait(false))
            Assert.That(Data(search).GetProperty("meetings").GetProperty("search").GetProperty("hits")[0].GetProperty("where").GetString(), Is.EqualTo("mark"));

        await ExportNotes().ConfigureAwait(false);
        var note = await File.ReadAllTextAsync(Path.Combine(_root, "notes", sha + ".md")).ConfigureAwait(false);
        Assert.That(note, Does.Contain($"> [!note] 0:00\n> Working on {link}\n"));

        var cleared = await Do("saveMarks", $"{{ sha256: \"{sha}\", marks: [] }}", UserKey).ConfigureAwait(false);
        Assert.That(cleared.Problem, Is.Null);
        Assert.That((await Do("saveMarks", $"{{ sha256: \"{sha}\", marks: [{{ at: -1, text: \"x\" }}] }}", UserKey).ConfigureAwait(false)).Problem, Is.EqualTo("BAD_MARK"));
    }

    [Test]
    public async Task Corrections_FixTheTranscript_TheSummary_AndTheNote_WithoutRewritingThem()
    {
        Start();
        var sha = await Transcribed("corrections").ConfigureAwait(false);
        var original = await File.ReadAllTextAsync(Path.Combine(_root, "transcripts", sha + ".json")).ConfigureAwait(false);
        const string word = "words"; // the fake transcriber writes "words in <chunk>"

        var saved = await Do("saveCorrections", $"{{ rules: [{{ from: \"{word}\", to: \"Kubernetes\" }}, {{ from: \"ship\", to: \"launch\" }}, {{ from: \"  \", to: \"x\" }}] }}", UserKey)
            .ConfigureAwait(false);

        Assert.That(saved.Problem, Is.Null);
        using (var rules = await Post("query { discover { app { corrections { rules { from to } } } } }", UserKey).ConfigureAwait(false))
            Assert.That(Data(rules).GetProperty("app").GetProperty("corrections").GetProperty("rules").GetArrayLength(), Is.EqualTo(2), "a rule with no words is dropped");
        using (var transcript = await Post($"query {{ discover {{ meetings {{ transcript(input: {{ sha256: \"{sha}\" }}) {{ lines {{ text }} }} }} }} }}", UserKey).ConfigureAwait(false))
        {
            var text = Data(transcript).GetProperty("meetings").GetProperty("transcript").GetProperty("lines")[0].GetProperty("text").GetString();
            Assert.That(text, Does.StartWith("Kubernetes"));
        }

        await Health().ConfigureAwait(false);
        await WaitFor(sha, "Summarized").ConfigureAwait(false);
        Assert.That(_model.Prompts.Single(), Does.Contain("Kubernetes").And.Contain("Names and terms spelled this way: Kubernetes, launch"));
        using (var summary = await Post($"query {{ discover {{ meetings {{ summary(input: {{ sha256: \"{sha}\" }}) {{ decisions }} }} }} }}", UserKey).ConfigureAwait(false))
            Assert.That(Data(summary).GetProperty("meetings").GetProperty("summary").GetProperty("decisions")[0].GetString(), Is.EqualTo("launch it"));

        await ExportNotes().ConfigureAwait(false);
        Assert.That(await File.ReadAllTextAsync(Path.Combine(_root, "notes", sha + ".md")).ConfigureAwait(false), Does.Contain("- launch it"));
        Assert.That(await File.ReadAllTextAsync(Path.Combine(_root, "transcripts", sha + ".json")).ConfigureAwait(false), Is.EqualTo(original), "the transcript on disk is untouched");
    }

    [Test]
    public async Task Asking_AnswersFromTheMeetings_AndCitesThem()
    {
        Start();
        var sha = await Transcribed("budget talk").ConfigureAwait(false);
        await Health().ConfigureAwait(false);
        await WaitFor(sha, "Summarized").ConfigureAwait(false);
        _model.Answer = """{ "answer": "You agreed to **ship it**.", "sources": [1, 7] }""";

        using var response = await Post("query { discover { meetings { ask(input: { question: \"What did we decide to ship?\" }) { answer problem sources { sha256 title } } } } }", UserKey)
            .ConfigureAwait(false);

        var ask = Data(response).GetProperty("meetings").GetProperty("ask");
        Assert.That(ask.GetProperty("problem").ValueKind, Is.EqualTo(JsonValueKind.Null));
        Assert.That(ask.GetProperty("answer").GetString(), Is.EqualTo("You agreed to **ship it**."));
        Assert.That(ask.GetProperty("sources").GetArrayLength(), Is.EqualTo(1), "a meeting number it wasn't given is dropped");
        Assert.That(ask.GetProperty("sources")[0].GetProperty("sha256").GetString(), Is.EqualTo(sha));
        Assert.That(_model.Prompts.Last(), Does.Contain("[1] budget talk").And.Contain("Decision: Ship it").And.Contain("Question: What did we decide to ship?"));
    }

    [Test]
    public async Task Asking_WithTheModelDown_IsRefused()
    {
        Start();
        _model.Up = false;
        await Health().ConfigureAwait(false);

        using var response = await Post("query { discover { meetings { ask(input: { question: \"Anything?\" }) { answer problem } } } }", UserKey).ConfigureAwait(false);

        Assert.That(Data(response).GetProperty("meetings").GetProperty("ask").GetProperty("problem").GetString(), Is.EqualTo("MODEL_UNAVAILABLE"));
    }

    [Test]
    public async Task Settings_ShowEveryValue_ButKeysOnlyAsSet()
    {
        Start(keepAudio: true);

        using var response = await Post("query { discover { app { settings { keepAudio settings { name variable value default changed secret } } } } }", UserKey)
            .ConfigureAwait(false);

        var view = Data(response).GetProperty("app").GetProperty("settings");
        Assert.That(view.GetProperty("keepAudio").GetBoolean(), Is.True);
        var settings = view.GetProperty("settings").EnumerateArray().ToDictionary(s => s.GetProperty("name").GetString() ?? "", s => s, StringComparer.Ordinal);
        Assert.That(settings["KeepAudio"].GetProperty("value").GetString(), Is.EqualTo("true"));
        Assert.That(settings["KeepAudio"].GetProperty("changed").GetBoolean(), Is.True);
        Assert.That(settings["KeepAudio"].GetProperty("variable").GetString(), Is.EqualTo("Ollo__KeepAudio"));
        Assert.That(settings["Threads"].GetProperty("changed").GetBoolean(), Is.False);
        Assert.That(settings["Keys:User"].GetProperty("value").GetString(), Is.EqualTo("set"));
        Assert.That(response.RootElement.ToString(), Does.Not.Contain(UserKey).And.Not.Contain(SyncKey));
    }

    [Test]
    public async Task TheSyncKey_CannotReadTheSettings()
    {
        Start();

        using var response = await Post("query { discover { app { settings { keepAudio } } } }", SyncKey).ConfigureAwait(false);

        Assert.That(ErrorCodes(response), Does.Contain("TRAX_AUTHORIZATION"));
    }

    [Test]
    public async Task AKeptRecording_CanBePlayed_WithTheUserKeyOnly()
    {
        Start(keepAudio: true);
        var sha = await Transcribed("kept audio").ConfigureAwait(false);

        var client = App.CreateClient();
        Assert.That((await client.GetAsync(new Uri($"/recordings/{sha}/audio", UriKind.Relative)).ConfigureAwait(false)).StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        client.DefaultRequestHeaders.Add("X-Api-Key", UserKey);
        using var audio = await client.GetAsync(new Uri($"/recordings/{sha}/audio", UriKind.Relative)).ConfigureAwait(false);

        Assert.That(audio.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(audio.Content.Headers.ContentType?.MediaType, Is.EqualTo("audio/mp4"));
        Assert.That(await audio.Content.ReadAsStringAsync().ConfigureAwait(false), Is.EqualTo("kept audio"));
    }

    [Test]
    public async Task WithoutKeepAudio_ThereIsNothingToPlay()
    {
        Start();
        var sha = await Transcribed("gone audio").ConfigureAwait(false);

        var client = App.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", UserKey);
        using var audio = await client.GetAsync(new Uri($"/recordings/{sha}/audio", UriKind.Relative)).ConfigureAwait(false);

        Assert.That(audio.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    private WebApplicationFactory<Program> App => _app ?? throw new InvalidOperationException("Not started.");

    private async Task<HealthOutput> Health()
    {
        var scope = App.Services.CreateAsyncScope();
        await using var _ = scope.ConfigureAwait(false);
        return await scope.ServiceProvider.GetRequiredService<IHealthTrain>().Run(new HealthInput()).ConfigureAwait(false);
    }

    private async Task ExportNotes()
    {
        var scope = App.Services.CreateAsyncScope();
        await using var _ = scope.ConfigureAwait(false);
        await scope.ServiceProvider.GetRequiredService<IExportNotesTrain>().Run(new ExportNotesInput()).ConfigureAwait(false);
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
            using var response = await Post("query { discover { meetings { timeline { meetings { sha256 state } } } } }", UserKey).ConfigureAwait(false);
            now = Data(response).GetProperty("meetings").GetProperty("timeline").GetProperty("meetings").EnumerateArray()
                .Where(m => string.Equals(m.GetProperty("sha256").GetString(), sha, StringComparison.Ordinal))
                .Select(m => m.GetProperty("state").GetString())
                .FirstOrDefault();
            if (!string.Equals(now, state, StringComparison.Ordinal))
                await Task.Delay(250).ConfigureAwait(false);
        }
        return now;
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

    private static JsonElement Data(JsonDocument response)
    {
        Assert.That(ErrorCodes(response), Is.Empty, response.RootElement.ToString());
        return response.RootElement.GetProperty("data").GetProperty("discover").Clone();
    }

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
