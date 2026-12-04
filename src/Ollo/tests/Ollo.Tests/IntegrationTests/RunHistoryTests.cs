using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ollo.Audio;
using Ollo.Summaries;
using Ollo.Tests.Fakes;
using Ollo.Trains.Health;
using Ollo.Trains.Live.Gist;
using Ollo.Trains.Live.Tag;
using Ollo.Trains.Notes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Ollo.Tests.IntegrationTests;

/// <summary>
/// What the database keeps of a meeting's words: nothing outside the meeting's own record. Run history (Trax's
/// metadata), recorded decisions and every other table hold no transcript, summary, question or search text, a
/// discarded meeting keeps neither its file name nor its gist, and whatever an older version kept is wiped when the
/// app starts. The real host on a real SQLite file, speech tools and the model faked.
/// </summary>
[TestFixture]
public class RunHistoryTests
{
    private const string SyncKey = "test-sync-key-0123456789abcdef0123456789";
    private const string UserKey = "test-user-key-0123456789abcdef0123456789";

    // Words that appear only where the test put them, so finding one in a table means it was copied there.
    private const string Spoken = "zebraspoken";
    private const string Summary = "okapisummary";
    private const string Decision = "narwhaldecision";
    private const string Gist = "quokkagist";
    private const string FileName = "wombatfile";
    private const string Question = "axolotlquestion";
    private const string Answer = "pangolinanswer";
    private const string LiveLine = "tapirlive";
    private const string LiveSummary = "dugonglive";
    private const string Old = "oldcontentmarker";

    // What you wrote about the meeting, kept in its entry.
    private const string Title = "lemurtitle";
    private const string Notes = "ibexnotes";
    private const string Tag = "civettag";
    private const string Mark = "yakmark";
    private const string Speaker = "Zorilla";
    private const string Ticked = "marmotdone";

    private static readonly string[] Content =
    [
        Spoken, Summary, Decision, Gist, FileName, Question, Answer, LiveLine, LiveSummary, Old, Title, Notes, Tag, Mark, Speaker, Ticked,
    ];

    private string _root = "";
    private FakeModel _model = new();
    private WebApplicationFactory<Program>? _app;

    private string Database => Path.Combine(_root, "meetings.db");

    [SetUp]
    public void Root()
    {
        _root = Path.Combine(Path.GetTempPath(), "ollo-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    private void Start()
    {
        _model.Dispose();
        _model = new FakeModel();
        var model = _model;
        var tools = new FakeTools { Words = Spoken };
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
        _ = _app.Services; // starts the host, and with it the startup wipe
    }

    private async Task StopHost()
    {
        if (_app is not null)
            await _app.DisposeAsync().ConfigureAwait(false);
        _app = null;
        SqliteConnection.ClearAllPools();
    }

    [TearDown]
    public async ValueTask Stop()
    {
        await StopHost().ConfigureAwait(false);
        _model.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    [Test]
    public async Task Transcribing_Summarizing_Asking_Searching_AndLiveTags_LeaveNoWordsInTheDatabase()
    {
        Start();
        var sha = await UsedEverywhere().ConfigureAwait(false);
        await ExportNotes().ConfigureAwait(false); // as every 20 s

        Assert.That(string.Join("; ", await Found(skipMeetingRecords: true).ConfigureAwait(false)), Is.Empty, "the meeting's words are only in its own record");
        Assert.That(await Count("SELECT count(*) FROM metadata").ConfigureAwait(false), Is.GreaterThan(5), "every run still leaves its row");
        Assert.That(await Count("SELECT count(*) FROM decision").ConfigureAwait(false), Is.GreaterThan(0), "decisions are still recorded");
        Assert.That(
            await Count("SELECT count(*) FROM decision WHERE state_hash IS NOT NULL AND state_hash NOT LIKE 'k1:%'").ConfigureAwait(false),
            Is.Zero,
            "a decision's state is recorded only as a keyed hash"
        );

        Assert.That((await Discard(sha).ConfigureAwait(false)).Problem, Is.Null);
        await ExportNotes().ConfigureAwait(false);
        Assert.That(string.Join("; ", await Found(skipMeetingRecords: false).ConfigureAwait(false)), Is.Empty, "a discarded meeting keeps neither its file name, its gist, nor anything you wrote about it");
    }

    [Test]
    public async Task WhatAnOlderVersionKept_IsWipedAtStartup()
    {
        Start();
        var sha = await UsedEverywhere().ConfigureAwait(false);
        Assert.That((await Discard(sha).ConfigureAwait(false)).Problem, Is.Null);
        await StopHost().ConfigureAwait(false);

        // As an older version left it: every run's input and output, a hash of each decision's state, and the
        // discarded meeting's file name and gist, its withdrawn note's file name, and its entry as you left it.
        const string content = "name NOT LIKE '%IHealthTrain%' AND name NOT LIKE '%IExportNotesTrain%'";
        await Execute(
                $"UPDATE metadata SET name = '{OldLabel}' WHERE id = (SELECT min(id) FROM metadata WHERE {content})",
                $"UPDATE metadata SET input = '{{\"lines\":\"{Old}\"}}', output = '{{\"text\":\"{Old}\"}}' WHERE {content}",
                $"UPDATE metadata SET invoke_output = '{{\"gist\":\"{Old}\"}}' WHERE name LIKE '%Summarize%'",
                $"UPDATE work_queue SET input = '{{\"fileName\":\"{Old}.m4a\"}}' WHERE manifest_id IS NULL",
                "UPDATE decision SET state_hash = 'c0ffee'",
                $"UPDATE snapshot_draft SET context = json_set(context, '$.gist', '{Old}', '$.fileName', '{Old}.m4a') WHERE machine IN ('meeting', 'note')",
                $"UPDATE snapshot_draft SET state = 'Filed', context = json_set(context, '$.title', '{Old}', '$.notes', '{Old}') WHERE machine = 'entry'"
            )
            .ConfigureAwait(false);
        Assert.That(await Found(skipMeetingRecords: false).ConfigureAwait(false), Is.Not.Empty);

        Start(); // the wipe runs as the host starts, before any export

        Assert.That(string.Join("; ", await Found(skipMeetingRecords: false).ConfigureAwait(false)), Is.Empty);
        Assert.That(await Count("SELECT count(*) FROM decision WHERE state_hash = 'c0ffee'").ConfigureAwait(false), Is.Zero);
        Assert.That(
            await Count($"SELECT count(*) FROM metadata WHERE name = '{OldLabel}' AND (input IS NOT NULL OR output IS NOT NULL)").ConfigureAwait(false),
            Is.Zero,
            "an older version's keep-or-dismiss labels go too"
        );
    }

    /// <summary>The run name older versions gave a keep or a dismiss on the live agenda, whose input they kept.</summary>
    private const string OldLabel = "Ollo.Trains.Live.Label.ILabelLiveItemTrain";

    /// <summary>A meeting transcribed and summarized, then read, asked about, searched, and tagged and summed up live.</summary>
    private async Task<string> UsedEverywhere()
    {
        _model.Answer = ModelNotes();
        var sha = await Transcribed(FileName).ConfigureAwait(false);
        await Health().ConfigureAwait(false);
        Assert.That(await WaitFor(sha, "Summarized").ConfigureAwait(false), Is.EqualTo("Summarized"));

        Assert.That((await Do("editMeeting", $"{{ sha256: \"{sha}\", title: \"{Title}\", notes: \"{Notes}\", tags: [\"{Tag}\"] }}", UserKey).ConfigureAwait(false)).Problem, Is.Null);
        Assert.That((await Do("saveMarks", $"{{ sha256: \"{sha}\", marks: [{{ at: 1, text: \"{Mark}\" }}] }}", UserKey).ConfigureAwait(false)).Problem, Is.Null);
        Assert.That((await Do("nameSpeakers", $"{{ sha256: \"{sha}\", names: [{{ label: \"Speaker 1\", name: \"{Speaker}\" }}] }}", UserKey).ConfigureAwait(false)).Problem, Is.Null);
        Assert.That((await Do("setActionDone", $"{{ sha256: \"{sha}\", task: \"{Ticked}\", done: true }}", UserKey).ConfigureAwait(false)).Problem, Is.Null);

        using (var read = await Post($"query {{ discover {{ meetings {{ transcript(input: {{ sha256: \"{sha}\" }}) {{ lines {{ text }} }} summary(input: {{ sha256: \"{sha}\" }}) {{ summary decisions }} }} }} }}", UserKey).ConfigureAwait(false))
            Assert.That(read.RootElement.ToString(), Does.Contain(Spoken).And.Contain(Summary));

        _model.Answer = $$"""{ "answer": "{{Answer}}", "sources": [1] }""";
        using (var ask = await Post($"query {{ discover {{ meetings {{ ask(input: {{ question: \"What about {Question}?\" }}) {{ answer problem }} }} }} }}", UserKey).ConfigureAwait(false))
            Assert.That(ask.RootElement.ToString(), Does.Contain(Answer));

        using (var search = await Post($"query {{ discover {{ meetings {{ search(input: {{ text: \"{Spoken}\" }}) {{ hits {{ snippet }} }} }} }} }}", UserKey).ConfigureAwait(false))
            Assert.That(search.RootElement.ToString(), Does.Contain(Spoken));

        var scope = App.Services.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            await scope.ServiceProvider.GetRequiredService<ITagLiveTrain>()
                .Run(new LiveWindow { Before = $"Earlier {LiveLine}", LastLines = $"We settle on {LiveLine}." })
                .ConfigureAwait(false);
            _model.Answer = $$"""{ "gist": "{{LiveSummary}}" }""";
            var gist = await scope.ServiceProvider.GetRequiredService<ILiveGistTrain>().Run(new LiveSoFar { Lines = $"So far {LiveLine}." }).ConfigureAwait(false);
            Assert.That(gist.Gist, Is.EqualTo(LiveSummary));
        }
        return sha;
    }

    private static string ModelNotes() =>
        JsonSerializer.Serialize(new
        {
            title = "A title",
            gist = Gist,
            summary = $"They talked about {Summary}.",
            decisions = new[] { new { text = Decision, turns = new[] { 1 } } },
            actionItems = Array.Empty<object>(),
            questions = Array.Empty<string>(),
            tags = Array.Empty<string>(),
            misheard = Array.Empty<object>(),
        });

    /// <summary>
    /// Every place in the database a word of <see cref="Content"/> is found, as "table.column: word". With
    /// <paramref name="skipMeetingRecords"/>, the machines' own records (snapshot_draft.context) are left out: a meeting
    /// in use keeps its file name and gist there.
    /// </summary>
    private async Task<List<string>> Found(bool skipMeetingRecords)
    {
        var found = new List<string>();
        var db = new SqliteConnection($"Data Source={Database};Mode=ReadOnly;Pooling=False");
        await using (db.ConfigureAwait(false))
        {
            await db.OpenAsync().ConfigureAwait(false);
            foreach (var table in await Strings(db, "SELECT name FROM sqlite_master WHERE type = 'table'").ConfigureAwait(false))
                foreach (var column in await Strings(db, $"SELECT name FROM pragma_table_info('{table}')").ConfigureAwait(false))
                {
                    if (skipMeetingRecords && string.Equals(table, "snapshot_draft", StringComparison.Ordinal) && string.Equals(column, "context", StringComparison.Ordinal))
                        continue;
                    foreach (var word in Content)
                        if (await Strings(db, $"SELECT 1 FROM \"{table}\" WHERE instr(lower(CAST(\"{column}\" AS TEXT)), '{word.ToLowerInvariant()}') > 0 LIMIT 1").ConfigureAwait(false) is [_, ..])
                            found.Add($"{table}.{column}: {word}");
                }
        }
        return found;
    }

    private static async Task<List<string>> Strings(SqliteConnection db, string sql)
    {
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

    private async Task<long> Count(string sql)
    {
        var db = new SqliteConnection($"Data Source={Database};Mode=ReadOnly;Pooling=False");
        await using (db.ConfigureAwait(false))
        {
            await db.OpenAsync().ConfigureAwait(false);
            return long.Parse((await Strings(db, sql).ConfigureAwait(false)).Single(), System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    private async Task Execute(params string[] statements)
    {
        var db = new SqliteConnection($"Data Source={Database};Pooling=False");
        await using (db.ConfigureAwait(false))
        {
            await db.OpenAsync().ConfigureAwait(false);
            foreach (var sql in statements)
            {
                var command = db.CreateCommand();
                await using (command.ConfigureAwait(false))
                {
                    command.CommandText = sql;
                    await command.ExecuteNonQueryAsync().ConfigureAwait(false);
                }
            }
        }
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
        Assert.That(await WaitFor(sha, "Transcribed").ConfigureAwait(false), Is.AnyOf("Transcribed", "Summarizing", "Summarized"));
        return sha;
    }

    private Task<(string? State, string? Problem)> Discard(string sha) => Do("discardMeeting", $"{{ sha256: \"{sha}\" }}", UserKey);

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

    private async Task<(string? State, string? Problem)> Do(string name, string input, string key)
    {
        using var response = await Post($"mutation {{ dispatch {{ {name}(input: {input}) {{ output {{ state problem }} }} }} }}", key).ConfigureAwait(false);
        Assert.That(response.RootElement.TryGetProperty("errors", out _), Is.False, response.RootElement.ToString());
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
}
