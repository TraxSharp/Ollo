using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Ollo.Audio;
using Ollo.Tests.Fakes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Ollo.Tests.IntegrationTests;

/// <summary>
/// The page's side: the timeline and transcript reads, and filing meetings and projects through their machines.
/// The real host on a fresh SQLite file, speech tools faked.
/// </summary>
[TestFixture]
public class LibraryTests
{
    private const string SyncKey = "test-sync-key-0123456789abcdef0123456789";
    private const string UserKey = "test-user-key-0123456789abcdef0123456789";

    private const string Timeline =
        "query { discover { meetings { timeline { meetings { sha256 fileName state recordedAt title projectKey tags notes archived } projects { key name archived } } } } }";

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

    [Test]
    public async Task AnAnnouncedMeeting_IsOnTheTimeline_WithWhenItWasRecorded()
    {
        var sha = Sha("one");
        await Do("announceMeeting", $"{{ fileName: \"standup.m4a\", sizeBytes: 3, sha256: \"{sha}\", recordedAt: \"2026-11-27T15:30:00-08:00\" }}", SyncKey)
            .ConfigureAwait(false);

        var meeting = await OnlyMeeting().ConfigureAwait(false);

        Assert.That(meeting.GetProperty("sha256").GetString(), Is.EqualTo(sha));
        Assert.That(meeting.GetProperty("fileName").GetString(), Is.EqualTo("standup.m4a"));
        Assert.That(meeting.GetProperty("state").GetString(), Is.EqualTo("Announced"));
        Assert.That(meeting.GetProperty("recordedAt").GetDateTimeOffset(), Is.EqualTo(DateTimeOffset.Parse("2026-11-27T23:30:00Z", System.Globalization.CultureInfo.InvariantCulture)));
        Assert.That(meeting.GetProperty("title").ValueKind, Is.EqualTo(JsonValueKind.Null));
        Assert.That(meeting.GetProperty("tags").GetArrayLength(), Is.Zero);
        Assert.That(meeting.GetProperty("archived").GetBoolean(), Is.False);
    }

    [Test]
    public async Task ARecordingOverTheUploadLimit_IsRefusedWhenAnnounced()
    {
        var limit = Ollo.Intake.RecordingUpload.MaxBytes;

        var over = await Do("announceMeeting", $"{{ fileName: \"long.wav\", sizeBytes: {(limit + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)}, sha256: \"{Sha("big")}\" }}", SyncKey)
            .ConfigureAwait(false);
        var at = await Do("announceMeeting", $"{{ fileName: \"long.wav\", sizeBytes: {limit.ToString(System.Globalization.CultureInfo.InvariantCulture)}, sha256: \"{Sha("just")}\" }}", SyncKey)
            .ConfigureAwait(false);

        Assert.That(over, Is.EqualTo(((string?)null, "TOO_BIG")));
        Assert.That(at, Is.EqualTo(("Announced", (string?)null)), "the limit itself is taken");
        Assert.That((await OnlyMeeting().ConfigureAwait(false)).GetProperty("sha256").GetString(), Is.EqualTo(Sha("just")), "nothing is started for the one refused");
    }

    [Test]
    public async Task Editing_FilesTheMeeting_UnderAProject_WithTidiedTags()
    {
        var sha = await Announced("two").ConfigureAwait(false);
        var project = await CreateProject("Client X").ConfigureAwait(false);

        var edit = await Do(
                "editMeeting",
                $"{{ sha256: \"{sha}\", title: \"  Kickoff  \", recordedAt: \"2026-11-20T09:00:00Z\", projectKey: \"{project}\", tags: [\"Work\", \" work \", \"design\", \"\"], notes: \"Bring the budget.\" }}",
                UserKey
            )
            .ConfigureAwait(false);
        Assert.That(edit, Is.EqualTo(("Filed", (string?)null)));

        var meeting = await OnlyMeeting().ConfigureAwait(false);
        Assert.That(meeting.GetProperty("title").GetString(), Is.EqualTo("Kickoff"));
        Assert.That(meeting.GetProperty("projectKey").GetString(), Is.EqualTo(project));
        Assert.That(meeting.GetProperty("tags").EnumerateArray().Select(t => t.GetString()), Is.EqualTo(new[] { "Work", "design" }));
        Assert.That(meeting.GetProperty("notes").GetString(), Is.EqualTo("Bring the budget."));
        Assert.That(meeting.GetProperty("recordedAt").GetDateTimeOffset().UtcDateTime.Hour, Is.EqualTo(9));
    }

    [Test]
    public async Task Editing_WhileTranscribing_DoesNotTranscribeAgain()
    {
        var sha = await Announced("three").ConfigureAwait(false);
        await File.WriteAllTextAsync(Path.Combine(_root, "intake", sha), "three").ConfigureAwait(false);
        Assert.That(await Do("meetingArrived", $"{{ sha256: \"{sha}\" }}", SyncKey).ConfigureAwait(false), Is.EqualTo(("Transcribing", (string?)null)));

        Assert.That(await Do("editMeeting", $"{{ sha256: \"{sha}\", title: \"Mid-run\" }}", UserKey).ConfigureAwait(false), Is.EqualTo(("Filed", (string?)null)));
        var state = await WaitFor(sha, s => !string.Equals(s, "Transcribing", StringComparison.Ordinal)).ConfigureAwait(false);

        Assert.That(state, Is.EqualTo("Transcribed"));
        Assert.That(_tools.Calls.Count(c => c.Contains("diarization", StringComparison.Ordinal)), Is.EqualTo(1));
        Assert.That((await OnlyMeeting().ConfigureAwait(false)).GetProperty("title").GetString(), Is.EqualTo("Mid-run"));
    }

    [TestCase("title: \"" + "x" + "\"", "NO_MEETING", false, TestName = "Editing a meeting that does not exist is refused")]
    [TestCase("projectKey: \"0123456789abcdef0123456789abcdef\"", "NO_PROJECT", true, TestName = "Filing under a project that does not exist is refused")]
    [TestCase("tags: [\"a\",\"b\",\"c\",\"d\",\"e\",\"f\",\"g\",\"h\",\"i\",\"j\",\"k\",\"l\",\"m\",\"n\",\"o\",\"p\",\"q\",\"r\",\"s\",\"t\",\"u\"]", "TOO_MANY_TAGS", true, TestName = "Twenty-one tags are refused")]
    public async Task BadEdits_AreRefused_WithAReason(string fields, string problem, bool announce)
    {
        var sha = announce ? await Announced("four").ConfigureAwait(false) : Sha("nowhere");

        var answer = await Do("editMeeting", $"{{ sha256: \"{sha}\", {fields} }}", UserKey).ConfigureAwait(false);

        Assert.That(answer.Problem, Is.EqualTo(problem));
    }

    [Test]
    public async Task ATitleLongerThan120_IsRefused()
    {
        var sha = await Announced("five").ConfigureAwait(false);

        var answer = await Do("editMeeting", $"{{ sha256: \"{sha}\", title: \"{new string('t', 121)}\" }}", UserKey).ConfigureAwait(false);

        Assert.That(answer.Problem, Is.EqualTo("BAD_TITLE"));
    }

    [Test]
    public async Task AnArchivedProject_TakesNoNewMeetings_AndCanBeRestored()
    {
        var sha = await Announced("six").ConfigureAwait(false);
        var project = await CreateProject("Old").ConfigureAwait(false);
        Assert.That((await Do("archiveProject", $"{{ key: \"{project}\", archived: true }}", UserKey).ConfigureAwait(false)).State, Is.EqualTo("Archived"));

        var refused = await Do("editMeeting", $"{{ sha256: \"{sha}\", projectKey: \"{project}\" }}", UserKey).ConfigureAwait(false);
        Assert.That(refused.Problem, Is.EqualTo("PROJECT_ARCHIVED"));

        Assert.That((await Do("archiveProject", $"{{ key: \"{project}\", archived: false }}", UserKey).ConfigureAwait(false)).State, Is.EqualTo("Active"));
        Assert.That((await Do("renameProject", $"{{ key: \"{project}\", name: \"New\" }}", UserKey).ConfigureAwait(false)).State, Is.EqualTo("Active"));
        using var timeline = await Post(Timeline, UserKey).ConfigureAwait(false);
        var p = Data(timeline).GetProperty("projects")[0];
        Assert.That(p.GetProperty("name").GetString(), Is.EqualTo("New"));
        Assert.That(p.GetProperty("archived").GetBoolean(), Is.False);
    }

    [Test]
    public async Task ArchivingAMeeting_MarksIt_AndArchivingTwiceHasNoTransition()
    {
        var sha = await Announced("seven").ConfigureAwait(false);

        Assert.That(await Do("archiveMeeting", $"{{ sha256: \"{sha}\", archived: true }}", UserKey).ConfigureAwait(false), Is.EqualTo(("Archived", (string?)null)));
        Assert.That((await OnlyMeeting().ConfigureAwait(false)).GetProperty("archived").GetBoolean(), Is.True);
        Assert.That((await Do("archiveMeeting", $"{{ sha256: \"{sha}\", archived: true }}", UserKey).ConfigureAwait(false)).Problem, Is.EqualTo("NO_TRANSITION"));
        Assert.That(await Do("archiveMeeting", $"{{ sha256: \"{sha}\", archived: false }}", UserKey).ConfigureAwait(false), Is.EqualTo(("Filed", (string?)null)));
    }

    [Test]
    public async Task TheTranscript_IsNotReadyUntilTranscribed_ThenReadsLineByLine()
    {
        var sha = await Announced("eight").ConfigureAwait(false);
        var query = $"query {{ discover {{ meetings {{ transcript(input: {{ sha256: \"{sha}\" }}) {{ ready lines {{ start speaker text }} }} }} }} }}";
        using (var before = await Post(query, UserKey).ConfigureAwait(false))
            Assert.That(Data(before, "transcript").GetProperty("ready").GetBoolean(), Is.False);

        await File.WriteAllTextAsync(Path.Combine(_root, "intake", sha), "eight").ConfigureAwait(false);
        await Do("meetingArrived", $"{{ sha256: \"{sha}\" }}", SyncKey).ConfigureAwait(false);
        await WaitFor(sha, s => !string.Equals(s, "Transcribing", StringComparison.Ordinal)).ConfigureAwait(false);

        using var after = await Post(query, UserKey).ConfigureAwait(false);
        var transcript = Data(after, "transcript");
        Assert.That(transcript.GetProperty("ready").GetBoolean(), Is.True);
        var first = transcript.GetProperty("lines")[0];
        Assert.That(first.GetProperty("speaker").GetString(), Is.EqualTo("Speaker 1"));
        Assert.That(first.GetProperty("text").GetString(), Is.EqualTo("words in 00000.wav"));
    }

    [TestCase("query { discover { meetings { timeline { meetings { sha256 } } } } }", TestName = "The sync key cannot read the timeline")]
    [TestCase("mutation { dispatch { createProject(input: { name: \"x\" }) { output { key } } } }", TestName = "The sync key cannot create a project")]
    [TestCase("mutation { dispatch { editMeeting(input: { sha256: \"x\" }) { output { state } } } }", TestName = "The sync key cannot file a meeting")]
    public async Task TheSyncKey_CannotReadOrFile(string document)
    {
        using var response = await Post(document, SyncKey).ConfigureAwait(false);

        Assert.That(ErrorCodes(response), Does.Contain("TRAX_AUTHORIZATION"));
    }

    private WebApplicationFactory<Program> App => _app ?? throw new InvalidOperationException("Not started.");

    private static string Sha(string content) =>
        Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(content)));

    private async Task<string> Announced(string content)
    {
        var sha = Sha(content);
        Directory.CreateDirectory(Path.Combine(_root, "intake"));
        var answer = await Do("announceMeeting", $"{{ fileName: \"{content}.m4a\", sizeBytes: {content.Length}, sha256: \"{sha}\" }}", SyncKey)
            .ConfigureAwait(false);
        Assert.That(answer, Is.EqualTo(("Announced", (string?)null)));
        return sha;
    }

    private async Task<string> CreateProject(string name)
    {
        using var response = await Post($"mutation {{ dispatch {{ createProject(input: {{ name: \"{name}\" }}) {{ output {{ key state problem }} }} }} }}", UserKey)
            .ConfigureAwait(false);
        var output = Output(response, "createProject");
        Assert.That(output.GetProperty("problem").ValueKind, Is.EqualTo(JsonValueKind.Null), response.RootElement.ToString());
        return output.GetProperty("key").GetString() ?? throw new AssertionException("no key");
    }

    private async Task<JsonElement> OnlyMeeting()
    {
        using var response = await Post(Timeline, UserKey).ConfigureAwait(false);
        var meetings = Data(response).GetProperty("meetings");
        Assert.That(meetings.GetArrayLength(), Is.EqualTo(1));
        return meetings[0].Clone();
    }

    private async Task<string?> WaitFor(string sha, Func<string?, bool> done)
    {
        string? state = null;
        for (var i = 0; i < 120; i++)
        {
            using var response = await Post(Timeline, UserKey).ConfigureAwait(false);
            state = Data(response).GetProperty("meetings").EnumerateArray()
                .Where(m => string.Equals(m.GetProperty("sha256").GetString(), sha, StringComparison.Ordinal))
                .Select(m => m.GetProperty("state").GetString())
                .FirstOrDefault();
            if (done(state))
                return state;
            await Task.Delay(250).ConfigureAwait(false);
        }
        return state;
    }

    private async Task<(string? State, string? Problem)> Do(string name, string input, string key)
    {
        using var response = await Post($"mutation {{ dispatch {{ {name}(input: {input}) {{ output {{ state problem }} }} }} }}", key)
            .ConfigureAwait(false);
        var output = Output(response, name);
        return (Str(output, "state"), Str(output, "problem"));
    }

    private static JsonElement Output(JsonDocument response, string name)
    {
        Assert.That(ErrorCodes(response), Is.Empty, response.RootElement.ToString());
        return response.RootElement.GetProperty("data").GetProperty("dispatch").GetProperty(name).GetProperty("output").Clone();
    }

    private static JsonElement Data(JsonDocument response, string field = "timeline")
    {
        Assert.That(ErrorCodes(response), Is.Empty, response.RootElement.ToString());
        return response.RootElement.GetProperty("data").GetProperty("discover").GetProperty("meetings").GetProperty(field).Clone();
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
