using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ollo.Audio;
using Ollo.Obsidian;
using Ollo.Tests.Fakes;
using Ollo.Trains.Notes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Ollo.Tests.IntegrationTests;

/// <summary>
/// How a meeting is filed, when changes overlap: ticks, reviews and notes sent at once all stick, and a meeting in a
/// project you archived can still be edited, from the page and from its note.
/// </summary>
[TestFixture]
public class EntryTests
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
                .UseSetting("Ollo:ModelUrl", "http://127.0.0.1:9/v1") // no model server here: summaries never start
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
    public async Task TicksSentAtOnce_AllStick()
    {
        var sha = await Announced("ticks").ConfigureAwait(false);
        var tasks = Numbers(8).Select(i => "Task " + i).ToList();

        var answers = await Task.WhenAll(tasks.Select(t => Do("setActionDone", $"{{ sha256: \"{sha}\", task: \"{t}\", done: true }}", UserKey))).ConfigureAwait(false);

        Assert.That(answers.Select(a => a.Problem), Is.All.Null);
        var done = (await Meeting(sha, "done").ConfigureAwait(false)).GetProperty("done").EnumerateArray().Select(d => d.GetString()).ToList();
        Assert.That(done, Is.EquivalentTo(tasks));

        var untick = await Task.WhenAll(tasks.Take(4).Select(t => Do("setActionDone", $"{{ sha256: \"{sha}\", task: \"{t}\", done: false }}", UserKey))).ConfigureAwait(false);
        Assert.That(untick.Select(a => a.Problem), Is.All.Null);
        done = (await Meeting(sha, "done").ConfigureAwait(false)).GetProperty("done").EnumerateArray().Select(d => d.GetString()).ToList();
        Assert.That(done, Is.EquivalentTo(tasks.Skip(4)));
    }

    [Test]
    public async Task ReviewsSentAtOnce_AllStick()
    {
        var sha = await Announced("reviews").ConfigureAwait(false);
        var items = Numbers(8).Select((n, i) => (Text: "Item " + n, Keep: i % 2 == 0)).ToList();

        var answers = await Task.WhenAll(items.Select(i =>
                Do("reviewItem", $"{{ sha256: \"{sha}\", kind: \"decision\", text: \"{i.Text}\", keep: {(i.Keep ? "true" : "false")} }}", UserKey)))
            .ConfigureAwait(false);

        Assert.That(answers.Select(a => a.Problem), Is.All.Null);
        var reviewed = (await Meeting(sha, "reviewed { kind text keep }").ConfigureAwait(false)).GetProperty("reviewed").EnumerateArray()
            .Select(r => (r.GetProperty("text").GetString() ?? "", r.GetProperty("keep").GetBoolean()))
            .ToList();
        Assert.That(reviewed, Is.EquivalentTo(items));
    }

    [Test]
    public async Task NotesAddedAtOnce_AllStick()
    {
        var sha = await Announced("marks").ConfigureAwait(false);

        var answers = await Task.WhenAll(Numbers(6).Select(i =>
                Do("saveMarks", $"{{ sha256: \"{sha}\", merge: true, marks: [{{ at: {i}, text: \"Note {i}\" }}] }}", UserKey)))
            .ConfigureAwait(false);

        Assert.That(answers.Select(a => a.Problem), Is.All.Null);
        var marks = (await Meeting(sha, "marks { at text }").ConfigureAwait(false)).GetProperty("marks").EnumerateArray()
            .Select(m => m.GetProperty("text").GetString())
            .ToList();
        Assert.That(marks, Is.EqualTo(Numbers(6).Select(i => "Note " + i)), "all of them, in time order");
    }

    [Test]
    public async Task AMeetingInAnArchivedProject_CanStillBeEdited_FromThePage()
    {
        var sha = await Announced("archived-page").ConfigureAwait(false);
        var project = await CreateProject("Alpha").ConfigureAwait(false);
        Assert.That((await Do("editMeeting", $"{{ sha256: \"{sha}\", projectKey: \"{project}\" }}", UserKey).ConfigureAwait(false)).Problem, Is.Null);
        Assert.That((await Do("archiveProject", $"{{ key: \"{project}\", archived: true }}", UserKey).ConfigureAwait(false)).State, Is.EqualTo("Archived"));

        var edit = await Do("editMeeting", $"{{ sha256: \"{sha}\", title: \"Renamed\", projectKey: \"{project}\" }}", UserKey).ConfigureAwait(false);

        Assert.That(edit.Problem, Is.Null);
        var meeting = await Meeting(sha, "title projectKey").ConfigureAwait(false);
        Assert.That(meeting.GetProperty("title").GetString(), Is.EqualTo("Renamed"));
        Assert.That(meeting.GetProperty("projectKey").GetString(), Is.EqualTo(project));

        var other = await Announced("archived-other").ConfigureAwait(false);
        Assert.That((await Do("editMeeting", $"{{ sha256: \"{other}\", projectKey: \"{project}\" }}", UserKey).ConfigureAwait(false)).Problem, Is.EqualTo("PROJECT_ARCHIVED"), "it still takes no new meetings");
    }

    [Test]
    public async Task AMeetingInAnArchivedProject_CanStillBeEdited_FromItsNote()
    {
        var sha = await Announced("archived-note").ConfigureAwait(false);
        await File.WriteAllTextAsync(Path.Combine(_root, "intake", sha), "archived-note").ConfigureAwait(false);
        await Do("meetingArrived", $"{{ sha256: \"{sha}\" }}", SyncKey).ConfigureAwait(false);
        Assert.That(await WaitFor(sha, "Transcribed").ConfigureAwait(false), Is.EqualTo("Transcribed"));
        var project = await CreateProject("Beta").ConfigureAwait(false);
        Assert.That((await Do("editMeeting", $"{{ sha256: \"{sha}\", projectKey: \"{project}\" }}", UserKey).ConfigureAwait(false)).Problem, Is.Null);
        Assert.That((await Do("archiveProject", $"{{ key: \"{project}\", archived: true }}", UserKey).ConfigureAwait(false)).State, Is.EqualTo("Archived"));
        await Export().ConfigureAwait(false);
        var note = await File.ReadAllTextAsync(Path.Combine(_root, "notes", sha + ".md")).ConfigureAwait(false);
        Assert.That(note, Does.Contain("[[Beta]]"));
        var edited = note.Replace(NoteWriter.MyNotesHint + "\n", NoteWriter.MyNotesHint + "\nStill on it.\n", StringComparison.Ordinal);
        Directory.CreateDirectory(Path.Combine(_root, "notes-in"));
        await File.WriteAllTextAsync(Path.Combine(_root, "notes-in", sha), edited).ConfigureAwait(false);
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(edited)));

        var answer = await Do("noteEdited", $"{{ sha256: \"{sha}\", hash: \"{hash}\" }}", SyncKey).ConfigureAwait(false);

        Assert.That(answer.Problem, Is.Null);
        var meeting = await Meeting(sha, "notes projectKey").ConfigureAwait(false);
        Assert.That(meeting.GetProperty("notes").GetString(), Is.EqualTo("Still on it."));
        Assert.That(meeting.GetProperty("projectKey").GetString(), Is.EqualTo(project));
    }

    /// <summary>"1" to "n" (as text, for the documents).</summary>
    private static IEnumerable<string> Numbers(int n) =>
        Enumerable.Range(1, n).Select(i => i.ToString(System.Globalization.CultureInfo.InvariantCulture));

    private WebApplicationFactory<Program> App => _app ?? throw new InvalidOperationException("Not started.");

    private async Task<string> Announced(string content)
    {
        var sha = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)));
        Directory.CreateDirectory(Path.Combine(_root, "intake"));
        var answer = await Do("announceMeeting", $"{{ fileName: \"{content}.m4a\", sizeBytes: {content.Length}, sha256: \"{sha}\" }}", SyncKey).ConfigureAwait(false);
        Assert.That(answer, Is.EqualTo(("Announced", (string?)null)));
        return sha;
    }

    private async Task<string> CreateProject(string name)
    {
        using var response = await Post($"mutation {{ dispatch {{ createProject(input: {{ name: \"{name}\" }}) {{ output {{ key problem }} }} }} }}", UserKey).ConfigureAwait(false);
        Assert.That(ErrorCodes(response), Is.Empty, response.RootElement.ToString());
        return response.RootElement.GetProperty("data").GetProperty("dispatch").GetProperty("createProject").GetProperty("output").GetProperty("key").GetString()
            ?? throw new AssertionException("no key");
    }

    private async Task Export()
    {
        var scope = App.Services.CreateAsyncScope();
        await using var _ = scope.ConfigureAwait(false);
        await scope.ServiceProvider.GetRequiredService<IExportNotesTrain>().Run(new ExportNotesInput()).ConfigureAwait(false);
    }

    private async Task<JsonElement> Meeting(string sha, string fields)
    {
        using var response = await Post($"query {{ discover {{ meetings {{ timeline {{ meetings {{ sha256 state {fields} }} }} }} }} }}", UserKey).ConfigureAwait(false);
        Assert.That(ErrorCodes(response), Is.Empty, response.RootElement.ToString());
        return response.RootElement.GetProperty("data").GetProperty("discover").GetProperty("meetings").GetProperty("timeline").GetProperty("meetings")
            .EnumerateArray()
            .Single(m => string.Equals(m.GetProperty("sha256").GetString(), sha, StringComparison.Ordinal))
            .Clone();
    }

    private async Task<string?> WaitFor(string sha, string state)
    {
        string? now = null;
        for (var i = 0; i < 120 && !string.Equals(now, state, StringComparison.Ordinal); i++)
        {
            now = (await Meeting(sha, "").ConfigureAwait(false)).GetProperty("state").GetString();
            if (!string.Equals(now, state, StringComparison.Ordinal))
                await Task.Delay(250).ConfigureAwait(false);
        }
        return now;
    }

    private async Task<(string? State, string? Problem)> Do(string name, string input, string key)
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
