using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ollo.Audio;
using Ollo.Machines;
using Ollo.Obsidian;
using Ollo.Summaries;
using Ollo.Tests.Fakes;
using Ollo.Trains.Health;
using Ollo.Trains.Notes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Trax.StateMachine;
using Trax.StateMachine.Persistence;

namespace Ollo.Tests.IntegrationTests;

/// <summary>
/// Obsidian notes: the export offers a note per transcribed meeting, the sync key lists and fetches it, and an edited
/// note sent back files the meeting. The trains the scheduler runs are run by the test.
/// </summary>
[TestFixture]
public class NoteSyncTests
{
    private const string SyncKey = "test-sync-key-0123456789abcdef0123456789";
    private const string UserKey = "test-user-key-0123456789abcdef0123456789";

    private string _root = "";
    private FakeModel _model = new();
    private WebApplicationFactory<Program>? _app;

    private void Start()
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
                .UseSetting("Ollo:TimeZone", "Pacific/Auckland")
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
    public async Task ATranscribedMeeting_IsOffered_Fetched_ThenOfferedAgainWhenItChanges()
    {
        Start();
        var sha = await Transcribed("one").ConfigureAwait(false);

        Assert.That(await Export().ConfigureAwait(false), Is.EqualTo(1));
        Assert.That(await Export().ConfigureAwait(false), Is.Zero, "nothing changed, nothing offered");
        var pending = await Pending().ConfigureAwait(false);
        Assert.That(pending, Has.Count.EqualTo(1));
        var (version, hash, fileName) = pending[sha];
        var text = await File.ReadAllTextAsync(Path.Combine(_root, "notes", sha + ".md")).ConfigureAwait(false);
        Assert.That(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text))), Is.EqualTo(hash));
        Assert.That(fileName, Does.EndWith(" one.md"));
        Assert.That(File.Exists(Path.Combine(_root, "notes", "outbox.version")), Is.True);

        Assert.That((await Do("noteFetched", $"{{ sha256: \"{sha}\", version: {(version + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)} }}", SyncKey).ConfigureAwait(false)).Problem, Is.EqualTo("STALE"));
        Assert.That(await Do("noteFetched", $"{{ sha256: \"{sha}\", version: {version.ToString(System.Globalization.CultureInfo.InvariantCulture)} }}", SyncKey).ConfigureAwait(false), Is.EqualTo(("Delivered", (string?)null)));
        Assert.That(await Pending().ConfigureAwait(false), Is.Empty);
        Assert.That(File.Exists(Path.Combine(_root, "notes", sha + ".md")), Is.False, "a fetched note is not kept for the sync key to read");
        Assert.That(await GetNote(sha).ConfigureAwait(false), Is.EqualTo(System.Net.HttpStatusCode.NotFound));

        await Do("editMeeting", $"{{ sha256: \"{sha}\", title: \"Renamed on the page\" }}", UserKey).ConfigureAwait(false);
        Assert.That(await Export().ConfigureAwait(false), Is.EqualTo(1));
        var again = await Pending().ConfigureAwait(false);
        Assert.That(again[sha].Version, Is.EqualTo(version + 1));
        Assert.That(again[sha].FileName, Does.EndWith(" Renamed on the page.md"));
        Assert.That(await GetNote(sha).ConfigureAwait(false), Is.EqualTo(System.Net.HttpStatusCode.OK), "the new version is there to fetch");
    }

    [Test]
    public async Task AnEditedNote_FilesTheMeeting_AndTheNextVersionKeepsIt()
    {
        Start();
        var sha = await Transcribed("two").ConfigureAwait(false);
        await Export().ConfigureAwait(false);
        var note = await File.ReadAllTextAsync(Path.Combine(_root, "notes", sha + ".md")).ConfigureAwait(false);
        var edited = note
            .Replace("title: \"two\"", "title: Planning", StringComparison.Ordinal)
            .Replace("tags:\n  - \"meeting\"\n", "project: \"[[New Client]]\"\ntags:\n  - meeting\n  - budget\n", StringComparison.Ordinal)
            .Replace(NoteWriter.MyNotesHint + "\n", NoteWriter.MyNotesHint + "\nCall them back.\n", StringComparison.Ordinal);
        var hash = await SendBack(sha, edited).ConfigureAwait(false);

        Assert.That(await Do("noteEdited", $"{{ sha256: \"{sha}\", hash: \"{hash}\" }}", SyncKey).ConfigureAwait(false), Is.EqualTo(("Filed", (string?)null)));

        var timeline = await Timeline().ConfigureAwait(false);
        var m = timeline.GetProperty("meetings")[0];
        Assert.That(m.GetProperty("title").GetString(), Is.EqualTo("Planning"));
        Assert.That(m.GetProperty("notes").GetString(), Is.EqualTo("Call them back."));
        Assert.That(m.GetProperty("tags").EnumerateArray().Select(t => t.GetString()), Is.EqualTo(new[] { "budget" }));
        Assert.That(timeline.GetProperty("projects")[0].GetProperty("name").GetString(), Is.EqualTo("New Client"), "a project named in the note is started");
        Assert.That(File.Exists(Path.Combine(_root, "notes-in", sha)), Is.False);

        Assert.That(await Export().ConfigureAwait(false), Is.EqualTo(1));
        var next = await File.ReadAllTextAsync(Path.Combine(_root, "notes", sha + ".md")).ConfigureAwait(false);
        Assert.That(next, Does.Contain("project: \"[[New Client]]\"").And.Contain("Call them back.").And.Contain("title: \"Planning\""));
    }

    [Test]
    public async Task ANoteFromAnotherCopy_BringsTheMeetingBack_AndTheVaultCopyIsLeftAsItIs()
    {
        Start();
        var sha = await Transcribed("elsewhere").ConfigureAwait(false);
        await Export().ConfigureAwait(false);
        var note = (await File.ReadAllTextAsync(Path.Combine(_root, "notes", sha + ".md")).ConfigureAwait(false))
            .Replace(NoteWriter.MyNotesHint + "\n", NoteWriter.MyNotesHint + "\nFrom the other Mac.\n", StringComparison.Ordinal);

        // A fresh app: this meeting is only in the vault.
        await Stop().ConfigureAwait(false);
        Start();
        var hash = await SendBack(sha, note).ConfigureAwait(false);
        Assert.That(await Do("noteImported", $"{{ sha256: \"{sha}\", hash: \"{hash}\" }}", SyncKey).ConfigureAwait(false), Is.EqualTo(("RestoringTranscript", (string?)null)));
        Assert.That(await WaitFor(sha, "Transcribed").ConfigureAwait(false), Is.EqualTo("Transcribed"));

        var m = (await Timeline().ConfigureAwait(false)).GetProperty("meetings")[0];
        Assert.That(m.GetProperty("sha256").GetString(), Is.EqualTo(sha));
        Assert.That(m.GetProperty("notes").GetString(), Is.EqualTo("From the other Mac."));
        Assert.That(File.Exists(Path.Combine(_root, "transcripts", sha + ".json")), Is.True);
        Assert.That(await Export().ConfigureAwait(false), Is.Zero, "the vault already has this note: it isn't offered again");
        Assert.That(await Pending().ConfigureAwait(false), Is.Empty);
        Assert.That(await DeliveredHash(sha).ConfigureAwait(false), Is.EqualTo(Hash(note)), "read back, it writes the same note");
        Assert.That(File.Exists(Path.Combine(_root, "notes", sha + ".md")), Is.False, "the vault has it: there is nothing to fetch");

        await SendBack(sha, note).ConfigureAwait(false);
        Assert.That((await Do("noteImported", $"{{ sha256: \"{sha}\", hash: \"{hash}\" }}", SyncKey).ConfigureAwait(false)).Problem, Is.EqualTo("KNOWN"));
    }

    [Test]
    public async Task ASummarizedNote_ComesBackWithItsSummary_Decisions_ActionItems_AndQuestions()
    {
        Start();
        var sha = new string('a', 64);
        var note = SummarizedNote(sha);
        var hash = await SendBack(sha, note).ConfigureAwait(false);
        Assert.That(await Do("noteImported", $"{{ sha256: \"{sha}\", hash: \"{hash}\" }}", SyncKey).ConfigureAwait(false), Is.EqualTo(("Restoring", (string?)null)));
        Assert.That(await WaitFor(sha, "Summarized").ConfigureAwait(false), Is.EqualTo("Summarized"));

        using var response = await Post($"query {{ discover {{ meetings {{ summary(input: {{ sha256: \"{sha}\" }}) {{ gist summary decisions decisionNotes {{ at maybe }} actionItems {{ owner task maybe }} questions }} }} }} }}", UserKey).ConfigureAwait(false);
        var s = response.RootElement.GetProperty("data").GetProperty("discover").GetProperty("meetings").GetProperty("summary");
        Assert.That(s.GetProperty("gist").GetString(), Is.EqualTo("Planning the upgrade."));
        Assert.That(s.GetProperty("summary").GetString(), Is.EqualTo("## Merge order\nMerge first, then rebase."));
        Assert.That(s.GetProperty("decisions").EnumerateArray().Select(d => d.GetString()), Is.EqualTo(new[] { "Merge the PR first", "Try F# later" }));
        Assert.That(s.GetProperty("decisionNotes")[0].GetProperty("at").GetDouble(), Is.EqualTo(65));
        Assert.That(s.GetProperty("decisionNotes")[1].GetProperty("maybe").GetBoolean(), Is.True);
        Assert.That(s.GetProperty("actionItems")[1].GetProperty("owner").GetString(), Is.EqualTo("Speaker 1"));
        Assert.That(s.GetProperty("actionItems")[1].GetProperty("maybe").GetBoolean(), Is.True);
        Assert.That(s.GetProperty("questions")[0].GetString(), Is.EqualTo("Who owns auth?"));

        using var timeline = await Post("query { discover { meetings { timeline { meetings { title archived done tags marks { at text } } projects { name } } } } }", UserKey).ConfigureAwait(false);
        var t = timeline.RootElement.GetProperty("data").GetProperty("discover").GetProperty("meetings").GetProperty("timeline");
        var m = t.GetProperty("meetings")[0];
        Assert.That(m.GetProperty("title").GetString(), Is.EqualTo("Sprint Planning"));
        Assert.That(m.GetProperty("archived").GetBoolean(), Is.True);
        Assert.That(m.GetProperty("done")[0].GetString(), Is.EqualTo("Rebase the branches"));
        Assert.That(m.GetProperty("marks")[0].GetProperty("text").GetString(), Is.EqualTo("The ticket"));
        Assert.That(t.GetProperty("projects")[0].GetProperty("name").GetString(), Is.EqualTo("Client Project"));
    }

    /// <summary>A summarized meeting's note, as another copy of Ollo wrote it.</summary>
    private static string SummarizedNote(string sha) =>
        $"""
            ---
            meeting: "{sha}"
            title: "Sprint Planning"
            date: 2026-11-30T09:23
            minutes: 42
            project: "[[Client Project]]"
            tags:
              - "meeting"
              - "sprint-planning"
            speakers:
              - "You"
              - "Speaker 1"
            status: "Archived"
            ---
            > Planning the upgrade.

            ## Summary
            ## Merge order
            Merge first, then rebase.

            ## Decisions
            - Merge the PR first [1:05]
            - Try F# later *(maybe)*

            ## Action items
            - [x] **You**: Rebase the branches
            - [ ] **Speaker 1 (maybe)**: Look at EF Core

            ## Open questions
            - Who owns auth?

            ## My notes
            {NoteWriter.MyNotesHint}
            Ask Sam.

            ## Transcript
            **You** [0:00] Let's start.

            > [!note] 0:30
            > The ticket

            **Speaker 1** [1:05] Merge it first.

            """;

    [Test]
    public async Task ANoteTheLibraryWouldRefuse_StillComesBack_FiledAsFarAsItCanBe()
    {
        Start();
        var key = await CreateProject("Client Project").ConfigureAwait(false);
        Assert.That((await Do("archiveProject", $"{{ key: \"{key}\", archived: true }}", UserKey).ConfigureAwait(false)).Problem, Is.Null);
        var sha = new string('b', 64);
        var tags = string.Join("", Enumerable.Range(1, 25).Select(i => $"  - \"topic-{i.ToString(System.Globalization.CultureInfo.InvariantCulture)}\"\n")) + $"  - \"{new string('x', 40)}\"\n";
        var note = SummarizedNote(sha)
            .Replace("title: \"Sprint Planning\"", $"title: \"{new string('t', 200)}\"", StringComparison.Ordinal)
            .Replace("  - \"sprint-planning\"\n", tags, StringComparison.Ordinal)
            .Replace("Ask Sam.", new string('n', 25_000), StringComparison.Ordinal);
        var hash = await SendBack(sha, note).ConfigureAwait(false);

        Assert.That(await Do("noteImported", $"{{ sha256: \"{sha}\", hash: \"{hash}\" }}", SyncKey).ConfigureAwait(false), Is.EqualTo(("Restoring", (string?)null)));
        Assert.That(await WaitFor(sha, "Summarized").ConfigureAwait(false), Is.EqualTo("Summarized"));

        using var timeline = await Post("query { discover { meetings { timeline { meetings { title notes tags projectKey } } } } }", UserKey).ConfigureAwait(false);
        var m = timeline.RootElement.GetProperty("data").GetProperty("discover").GetProperty("meetings").GetProperty("timeline").GetProperty("meetings")[0];
        Assert.That(m.GetProperty("title").GetString(), Is.EqualTo(new string('t', 120)));
        Assert.That(m.GetProperty("tags").EnumerateArray().Select(t => t.GetString()), Is.EqualTo(Enumerable.Range(1, 20).Select(i => $"topic-{i.ToString(System.Globalization.CultureInfo.InvariantCulture)}")));
        Assert.That(m.GetProperty("notes").GetString(), Has.Length.EqualTo(20_000));
        Assert.That(m.GetProperty("projectKey").ValueKind, Is.EqualTo(JsonValueKind.Null), "an archived project is not filed into");
        Assert.That(await Export().ConfigureAwait(false), Is.Zero, "the vault already has this note: it isn't offered again");
        Assert.That(await Pending().ConfigureAwait(false), Is.Empty);
    }

    [Test]
    public async Task AnImportedNote_ForAnotherMeeting_IsNotAMeetingNote_AndNothingIsCreated()
    {
        Start();
        var sha = new string('c', 64);
        var hash = await SendBack(sha, SummarizedNote(new string('d', 64))).ConfigureAwait(false);

        Assert.That((await Do("noteImported", $"{{ sha256: \"{sha}\", hash: \"{hash}\" }}", SyncKey).ConfigureAwait(false)).Problem, Is.EqualTo("NOT_A_MEETING_NOTE"));

        Assert.That((await Timeline().ConfigureAwait(false)).GetProperty("meetings").GetArrayLength(), Is.Zero);
        Assert.That(File.Exists(Path.Combine(_root, "transcripts", sha + ".json")), Is.False);
        Assert.That(File.Exists(Path.Combine(_root, "transcripts", new string('d', 64) + ".json")), Is.False);
    }

    [Test]
    public async Task AnImportedNote_WithNoTranscript_IsNotAMeetingNote()
    {
        Start();
        var sha = new string('e', 64);
        var note = SummarizedNote(sha);
        var hash = await SendBack(sha, note[..note.IndexOf("## Transcript", StringComparison.Ordinal)]).ConfigureAwait(false);

        Assert.That((await Do("noteImported", $"{{ sha256: \"{sha}\", hash: \"{hash}\" }}", SyncKey).ConfigureAwait(false)).Problem, Is.EqualTo("NOT_A_MEETING_NOTE"));
        Assert.That((await Timeline().ConfigureAwait(false)).GetProperty("meetings").GetArrayLength(), Is.Zero);
    }

    [Test]
    public async Task AnImportedNote_ThatChanged_OrIsMissing_OrHasABadHash_IsRefused()
    {
        Start();
        var sha = new string('f', 64);
        var hash = await SendBack(sha, SummarizedNote(sha)).ConfigureAwait(false);

        Assert.That((await Do("noteImported", $"{{ sha256: \"{sha}\", hash: \"{new string('0', 64)}\" }}", SyncKey).ConfigureAwait(false)).Problem, Is.EqualTo("HASH_MISMATCH"));
        Assert.That((await Do("noteImported", $"{{ sha256: \"{sha.ToUpperInvariant()}\", hash: \"{hash}\" }}", SyncKey).ConfigureAwait(false)).Problem, Is.EqualTo("BAD_HASH"));
        Assert.That((await Do("noteImported", $"{{ sha256: \"{new string('1', 64)}\", hash: \"{hash}\" }}", SyncKey).ConfigureAwait(false)).Problem, Is.EqualTo("NOT_IN_NOTES_IN"));
        Assert.That((await Timeline().ConfigureAwait(false)).GetProperty("meetings").GetArrayLength(), Is.Zero);
        Assert.That(File.Exists(Path.Combine(_root, "notes-in", sha)), Is.True, "a refused copy is left for the next try");
    }

    [Test]
    public async Task TheOutbox_SaysThatNotesChanged_ButNotWhen()
    {
        Start();
        await Transcribed("outbox one").ConfigureAwait(false);
        Assert.That(await Export().ConfigureAwait(false), Is.EqualTo(1));
        var first = await SyncStateOutbox().ConfigureAwait(false);
        await Transcribed("outbox two").ConfigureAwait(false);
        Assert.That(await Export().ConfigureAwait(false), Is.EqualTo(1));
        var second = await SyncStateOutbox().ConfigureAwait(false);

        Assert.That(second, Is.Not.EqualTo(first), "a change is still a new value");
        foreach (var outbox in new[] { first, second })
        {
            Assert.That(outbox, Does.Match("^[A-Za-z0-9_-]{22,}$"), "a random token");
            Assert.That(long.TryParse(outbox, System.Globalization.CultureInfo.InvariantCulture, out _), Is.False, "not a count of ticks, which is a time");
        }
    }

    [Test]
    public async Task ADiscardedMeeting_LosesItsFiles_AndItsNoteIsWithdrawnFromTheVault()
    {
        Start();
        var delivered = await Transcribed("discard delivered").ConfigureAwait(false);
        var offered = await Transcribed("discard offered").ConfigureAwait(false);
        await Export().ConfigureAwait(false); // the scheduled export may have offered one of them already
        var pending = await Pending().ConfigureAwait(false);
        Assert.That(pending.Keys, Is.EquivalentTo(new[] { delivered, offered }));
        var version = pending[delivered].Version;
        Assert.That((await Do("noteFetched", $"{{ sha256: \"{delivered}\", version: {version.ToString(System.Globalization.CultureInfo.InvariantCulture)} }}", SyncKey).ConfigureAwait(false)).Problem, Is.Null);
        Directory.CreateDirectory(Path.Combine(_root, "index"));
        Directory.CreateDirectory(Path.Combine(_root, "summaries"));
        await File.WriteAllTextAsync(Path.Combine(_root, "index", delivered + ".json"), "{}").ConfigureAwait(false);
        await File.WriteAllTextAsync(Path.Combine(_root, "summaries", delivered + ".md"), "summary").ConfigureAwait(false);
        await SendBack(delivered, "an edit on its way").ConfigureAwait(false);
        var outbox = await SyncStateOutbox().ConfigureAwait(false);

        Assert.That(await Discard(delivered).ConfigureAwait(false), Is.EqualTo("Discarded"));
        Assert.That(await Discard(offered).ConfigureAwait(false), Is.EqualTo("Discarded"));

        foreach (var sha in new[] { delivered, offered })
            foreach (var file in new[] { $"transcripts/{sha}.json", $"transcripts/{sha}.md", $"summaries/{sha}.json", $"summaries/{sha}.md", $"index/{sha}.json", $"notes/{sha}.md", $"notes-in/{sha}" })
                Assert.That(File.Exists(Path.Combine(_root, file)), Is.False, file);
        Assert.That(await Pending().ConfigureAwait(false), Is.Empty, "a discarded meeting's note is not offered");
        Assert.That(await Withdrawn().ConfigureAwait(false), Is.EquivalentTo(new[] { delivered, offered }));
        Assert.That(await SyncStateOutbox().ConfigureAwait(false), Is.Not.EqualTo(outbox), "the sync job is told there is work");
        Assert.That(await Export().ConfigureAwait(false), Is.Zero);

        Assert.That(await Do("noteWithdrawn", $"{{ sha256: \"{delivered}\" }}", SyncKey).ConfigureAwait(false), Is.EqualTo(("Gone", (string?)null)));
        Assert.That(await Withdrawn().ConfigureAwait(false), Is.EqualTo(new[] { offered }));
        Assert.That((await Do("noteWithdrawn", $"{{ sha256: \"{delivered}\" }}", SyncKey).ConfigureAwait(false)).Problem, Is.Not.Null, "only once");
        Assert.That((await Do("noteWithdrawn", $"{{ sha256: \"{new string('9', 64)}\" }}", SyncKey).ConfigureAwait(false)).Problem, Is.EqualTo("NO_NOTE"));
    }

    [Test]
    public async Task AnOfferedNote_WhoseFileIsGone_IsWrittenAgain_AsTheSameVersion()
    {
        Start();
        var sha = await Transcribed("lost file").ConfigureAwait(false);
        await Export().ConfigureAwait(false);
        var offered = (await Pending().ConfigureAwait(false))[sha];
        var path = Path.Combine(_root, "notes", sha + ".md");
        var text = await File.ReadAllTextAsync(path).ConfigureAwait(false);

        var outbox = await SyncStateOutbox().ConfigureAwait(false);
        File.Delete(path); // as a fetch of the version before could, just as this one was written
        await Export().ConfigureAwait(false); // or the scheduled one
        Assert.That(await SyncStateOutbox().ConfigureAwait(false), Is.Not.EqualTo(outbox), "the sync job is told to look again");

        Assert.That(await File.ReadAllTextAsync(path).ConfigureAwait(false), Is.EqualTo(text));
        Assert.That((await Pending().ConfigureAwait(false))[sha], Is.EqualTo(offered));
        Assert.That(await GetNote(sha).ConfigureAwait(false), Is.EqualTo(System.Net.HttpStatusCode.OK));
    }

    [Test]
    public async Task ADeliveredNotesFile_IsDeletedByTheNextExport_ButANewerVersionIsKept()
    {
        Start();
        var sha = await Transcribed("delivered before").ConfigureAwait(false);
        await Export().ConfigureAwait(false);
        var path = Path.Combine(_root, "notes", sha + ".md");
        var text = await File.ReadAllTextAsync(path).ConfigureAwait(false);
        var version = (await Pending().ConfigureAwait(false))[sha].Version;
        await Do("noteFetched", $"{{ sha256: \"{sha}\", version: {version.ToString(System.Globalization.CultureInfo.InvariantCulture)} }}", SyncKey).ConfigureAwait(false);

        // Fetches once kept the file: a data folder from then still has it.
        await File.WriteAllTextAsync(path, text).ConfigureAwait(false);
        await Export().ConfigureAwait(false);
        Assert.That(File.Exists(path), Is.False, "the vault has this version");
        Assert.That(await GetNote(sha).ConfigureAwait(false), Is.EqualTo(System.Net.HttpStatusCode.NotFound));

        await File.WriteAllTextAsync(path, text + "\nnot the vault's\n").ConfigureAwait(false);
        await Export().ConfigureAwait(false);
        Assert.That(File.Exists(path), Is.True, "not the version the vault has");
    }

    [Test]
    public async Task AMeetingDiscardedWithoutItsFilesOrWithdraw_IsTidiedByTheNextExport()
    {
        Start();
        // Discarded before discards deleted anything: its files are there, and its note is in the vault.
        var before = await Transcribed("discarded long ago").ConfigureAwait(false);
        await Export().ConfigureAwait(false);
        var version = (await Pending().ConfigureAwait(false))[before].Version;
        await Do("noteFetched", $"{{ sha256: \"{before}\", version: {version.ToString(System.Globalization.CultureInfo.InvariantCulture)} }}", SyncKey).ConfigureAwait(false);
        await DiscardOnTheMachineOnly(before).ConfigureAwait(false);

        // An export that read the meeting before it was discarded, and offered its note after.
        var raced = await Transcribed("discarded mid-export").ConfigureAwait(false);
        Assert.That(await Discard(raced).ConfigureAwait(false), Is.EqualTo("Discarded"));
        await WithInstances(i => i.Start<NoteMachine>(NoteMachine.KeyFor(raced), NoteMachine.ContextFor(raced, 1, new string('1', 64), "stub.md"), CancellationToken.None)).ConfigureAwait(false);
        Directory.CreateDirectory(Path.Combine(_root, "notes"));
        await File.WriteAllTextAsync(Path.Combine(_root, "notes", raced + ".md"), "a stub").ConfigureAwait(false);
        var outbox = await SyncStateOutbox().ConfigureAwait(false);

        await Export().ConfigureAwait(false);

        foreach (var file in new[] { $"transcripts/{before}.json", $"transcripts/{before}.md", $"notes/{raced}.md" })
            Assert.That(File.Exists(Path.Combine(_root, file)), Is.False, file);
        Assert.That(await Pending().ConfigureAwait(false), Is.Empty);
        Assert.That(await Withdrawn().ConfigureAwait(false), Is.EquivalentTo(new[] { before, raced }));
        Assert.That(await SyncStateOutbox().ConfigureAwait(false), Is.Not.EqualTo(outbox), "the sync job is told there is work");
    }

    [Test]
    public async Task ANoteStoredPastTheEnd_IsKept_AndOnlyANewOneThereIsRefused()
    {
        Start();
        var sha = await Transcribed("stored late").ConfigureAwait(false);
        await WithInstances(i => i.Start<EntryMachine>(EntryMachine.KeyFor(sha), EntryMachine.ContextFor(sha, recordedAt: null), CancellationToken.None)).ConfigureAwait(false);
        var marks = new JsonObject { ["marks"] = new JsonArray(new JsonObject { ["at"] = 90000, ["text"] = "old" }) };
        Assert.That(await WithInstances(i => i.Advance<EntryMachine>(EntryMachine.KeyFor(sha), nameof(EntryTrigger.SetMarks), marks, CancellationToken.None)).ConfigureAwait(false), Is.InstanceOf<AdvanceOutcome.Advanced>());

        Assert.That((await Do("saveMarks", $"{{ sha256: \"{sha}\", marks: [{{ at: 90000, text: \"old\" }}, {{ at: 2, text: \"new\" }}] }}", UserKey).ConfigureAwait(false)).Problem, Is.Null);
        Assert.That((await Do("saveMarks", $"{{ sha256: \"{sha}\", marks: [{{ at: 90000, text: \"old\" }}, {{ at: 95000, text: \"later\" }}] }}", UserKey).ConfigureAwait(false)).Problem, Is.EqualTo("BAD_MARK"));
        Assert.That((await Do("saveMarks", $"{{ sha256: \"{sha}\", marks: [{{ at: 90000, text: \"old, changed\" }}] }}", UserKey).ConfigureAwait(false)).Problem, Is.EqualTo("BAD_MARK"));
        Assert.That((await Do("saveMarks", $"{{ sha256: \"{sha}\", marks: [{{ at: 2, text: \"new\" }}] }}", UserKey).ConfigureAwait(false)).Problem, Is.Null, "removing it is fine");
    }

    [Test]
    public async Task AnImportedNoteAtAMomentPastTheEnd_IsKeptAtTheEnd_AndLaterSavesWork()
    {
        Start();
        var sha = new string('7', 64);
        var note = SummarizedNote(sha).Replace("> The ticket\n", "> The ticket\n\n> [!note] 75:00\n> Late\n", StringComparison.Ordinal);
        var hash = await SendBack(sha, note).ConfigureAwait(false);
        Assert.That((await Do("noteImported", $"{{ sha256: \"{sha}\", hash: \"{hash}\" }}", SyncKey).ConfigureAwait(false)).Problem, Is.Null);
        Assert.That(await WaitFor(sha, "Summarized").ConfigureAwait(false), Is.EqualTo("Summarized"));

        using var timeline = await Post("query { discover { meetings { timeline { meetings { marks { at text } } } } } }", UserKey).ConfigureAwait(false);
        var marks = timeline.RootElement.GetProperty("data").GetProperty("discover").GetProperty("meetings").GetProperty("timeline").GetProperty("meetings")[0].GetProperty("marks");
        Assert.That(marks.EnumerateArray().Select(m => (m.GetProperty("at").GetDouble(), m.GetProperty("text").GetString())), Is.EqualTo(new[] { (30d, (string?)"The ticket"), (43 * 60d, (string?)"Late") }), "42 minutes, and a minute's leeway");
        var all = string.Join(", ", marks.EnumerateArray().Select(m => $"{{ at: {m.GetProperty("at").GetDouble().ToString(System.Globalization.CultureInfo.InvariantCulture)}, text: {JsonSerializer.Serialize(m.GetProperty("text").GetString())} }}"));
        Assert.That((await Do("saveMarks", $"{{ sha256: \"{sha}\", marks: [{all}, {{ at: 60, text: \"Another\" }}] }}", UserKey).ConfigureAwait(false)).Problem, Is.Null);
    }

    [Test]
    public async Task ANoteForADiscardedMeeting_IsNotImported()
    {
        Start();
        var sha = await Transcribed("discard then import").ConfigureAwait(false);
        await Export().ConfigureAwait(false);
        var note = await File.ReadAllTextAsync(Path.Combine(_root, "notes", sha + ".md")).ConfigureAwait(false);
        Assert.That(await Discard(sha).ConfigureAwait(false), Is.EqualTo("Discarded"));
        var hash = await SendBack(sha, note).ConfigureAwait(false);

        Assert.That(await Do("noteImported", $"{{ sha256: \"{sha}\", hash: \"{hash}\" }}", SyncKey).ConfigureAwait(false), Is.EqualTo(("Discarded", (string?)"DISCARDED")));
        Assert.That(File.Exists(Path.Combine(_root, "transcripts", sha + ".json")), Is.False);
        Assert.That(File.Exists(Path.Combine(_root, "notes-in", sha)), Is.False);
    }

    [Test]
    public async Task OneUnreadableSummary_DoesNotStopTheOtherNotes()
    {
        Start();
        var broken = await Transcribed("broken summary").ConfigureAwait(false);
        var fine = await Transcribed("fine summary").ConfigureAwait(false);
        Directory.CreateDirectory(Path.Combine(_root, "summaries"));
        await File.WriteAllTextAsync(Path.Combine(_root, "summaries", broken + ".json"), "{ \"notes\": { \"gist\": \"cut o").ConfigureAwait(false);

        Assert.That(await Export().ConfigureAwait(false), Is.GreaterThanOrEqualTo(1));
        Assert.That((await Pending().ConfigureAwait(false)).Keys, Does.Contain(fine));
        using var search = await Post("query { discover { meetings { search(input: { text: \"words\" }) { hits { sha256 } } } } }", UserKey).ConfigureAwait(false);
        Assert.That(ErrorCodes(search), Is.Empty, search.RootElement.ToString());
        using var summary = await Post($"query {{ discover {{ meetings {{ summary(input: {{ sha256: \"{broken}\" }}) {{ ready }} }} }} }}", UserKey).ConfigureAwait(false);
        Assert.That(ErrorCodes(summary), Is.Empty, summary.RootElement.ToString());
    }

    [Test]
    public async Task ANewCorrection_IsAChangeToEveryNote()
    {
        Start();
        var sha = await Transcribed("corrected later").ConfigureAwait(false);
        await Export().ConfigureAwait(false);
        Assert.That(await Export().ConfigureAwait(false), Is.Zero);
        var before = (await Pending().ConfigureAwait(false))[sha].Version;

        using var saved = await Post("mutation { dispatch { saveCorrections(input: { rules: [{ from: \"words\", to: \"phrases\" }], dismissed: [] }) { output { problem } } } }", UserKey).ConfigureAwait(false);
        Assert.That(ErrorCodes(saved), Is.Empty, saved.RootElement.ToString());
        await Export().ConfigureAwait(false); // or the scheduled one

        Assert.That((await Pending().ConfigureAwait(false))[sha].Version, Is.EqualTo(before + 1));
        Assert.That(await File.ReadAllTextAsync(Path.Combine(_root, "notes", sha + ".md")).ConfigureAwait(false), Does.Contain("phrases in"));
    }

    [Test]
    public async Task ANoteAtAMomentPastTheRecording_IsRefused_AndTheNotesStillExport()
    {
        Start();
        var sha = await Transcribed("late mark").ConfigureAwait(false);

        Assert.That((await Do("saveMarks", $"{{ sha256: \"{sha}\", marks: [{{ at: 1e15, text: \"x\" }}] }}", UserKey).ConfigureAwait(false)).Problem, Is.EqualTo("BAD_MARK"));
        Assert.That((await Do("saveMarks", $"{{ sha256: \"{sha}\", marks: [{{ at: 100000, text: \"x\" }}] }}", UserKey).ConfigureAwait(false)).Problem, Is.EqualTo("BAD_MARK"));
        Assert.That((await Do("saveMarks", $"{{ sha256: \"{sha}\", marks: [{{ at: 1.5, text: \"x\" }}] }}", UserKey).ConfigureAwait(false)).Problem, Is.Null);
        await Export().ConfigureAwait(false);
        Assert.That(await File.ReadAllTextAsync(Path.Combine(_root, "notes", sha + ".md")).ConfigureAwait(false), Does.Contain("> [!note] 0:01\n> x\n"));
    }

    [Test]
    public async Task AnEditedNote_WhoseHashDoesNotMatch_IsRefused()
    {
        Start();
        var sha = await Transcribed("three").ConfigureAwait(false);
        await SendBack(sha, "---\ntitle: x\n---\n").ConfigureAwait(false);

        var answer = await Do("noteEdited", $"{{ sha256: \"{sha}\", hash: \"{new string('0', 64)}\" }}", SyncKey).ConfigureAwait(false);

        Assert.That(answer.Problem, Is.EqualTo("HASH_MISMATCH"));
    }

    [Test]
    public async Task AutoSync_AsksLikeSyncNow_AndThePagesSwitchTurnsItOff()
    {
        Start();
        Assert.That((await Do("requestAutoSync", "{}", SyncKey).ConfigureAwait(false)).Problem, Is.EqualTo("NOT_SET_UP"));
        await Do("reportVault", "{ remote: \"git@github.com:x/y.git\", changed: [], changedFiles: 2 }", SyncKey).ConfigureAwait(false);

        Assert.That(await Do("requestAutoSync", "{}", SyncKey).ConfigureAwait(false), Is.EqualTo(("SyncRequested", (string?)null)));
        Assert.That(File.Exists(Path.Combine(_root, "notes", "sync.request")), Is.True);
        using (var view = await Post("query { discover { meetings { timeline { vault { lastAuto autoSync } } } } }", UserKey).ConfigureAwait(false))
            Assert.That(view.RootElement.GetProperty("data").GetProperty("discover").GetProperty("meetings").GetProperty("timeline").GetProperty("vault").GetProperty("lastAuto").GetBoolean(), Is.True);

        Assert.That((await Do("setAutoSync", "{ enabled: false }", UserKey).ConfigureAwait(false)).Problem, Is.Null, "allowed mid-sync too");
        Assert.That(await File.ReadAllTextAsync(Path.Combine(_root, "notes", "autosync")).ConfigureAwait(false), Is.EqualTo("off"));
        Assert.That((await Do("requestAutoSync", "{}", SyncKey).ConfigureAwait(false)).Problem, Is.EqualTo("AUTO_SYNC_OFF"));
    }

    [TestCase("mutation { dispatch { requestAutoSync(input: {}) { output { state } } } }", TestName = "The user key cannot ask for an auto-sync")]
    [TestCase("query { discover { meetings { pendingNotes { notes { sha256 } } } } }", TestName = "The user key cannot list pending notes")]
    [TestCase("mutation { dispatch { noteEdited(input: { sha256: \"x\", hash: \"y\" }) { output { state } } } }", TestName = "The user key cannot send a note edit")]
    public async Task NoteMoves_AreTheSyncJobs(string document)
    {
        Start();

        using var response = await Post(document, UserKey).ConfigureAwait(false);

        Assert.That(ErrorCodes(response), Does.Contain("TRAX_AUTHORIZATION"));
    }

    /// <summary>Moves the meeting to Discarded on its machine alone, as discards did before they deleted anything.</summary>
    private async Task DiscardOnTheMachineOnly(string sha)
    {
        for (var i = 0; i < 120; i++)
        {
            if (await WithInstances(m => m.Advance<MeetingMachine>(MeetingMachine.KeyFor(sha), nameof(MeetingTrigger.Discard), input: null, CancellationToken.None)).ConfigureAwait(false) is AdvanceOutcome.Advanced)
                return;
            await Task.Delay(250).ConfigureAwait(false);
        }
        Assert.Fail("the meeting could not be discarded");
    }

    private async Task<T> WithInstances<T>(Func<IMachineInstances, Task<T>> use)
    {
        var scope = App.Services.CreateAsyncScope();
        await using var _ = scope.ConfigureAwait(false);
        return await use(scope.ServiceProvider.GetRequiredService<IMachineInstances>()).ConfigureAwait(false);
    }

    private async Task<string?> DeliveredHash(string sha)
    {
        var scope = App.Services.CreateAsyncScope();
        await using var _ = scope.ConfigureAwait(false);
        var notes = await scope.ServiceProvider.GetRequiredService<Ollo.Catalog.MeetingCatalog>().Notes(CancellationToken.None).ConfigureAwait(false);
        return notes.FirstOrDefault(n => string.Equals(n.Note.Sha256, sha, StringComparison.Ordinal))?.Note.Hash;
    }

    private static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private async Task<System.Net.HttpStatusCode> GetNote(string sha)
    {
        var client = App.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", SyncKey);
        using var response = await client.GetAsync(new Uri($"/notes/{sha}", UriKind.Relative)).ConfigureAwait(false);
        return response.StatusCode;
    }

    /// <summary>The outbox version <c>GET /sync/state</c> answers without a key: the sync job's cue to ask what changed.</summary>
    private async Task<string?> SyncStateOutbox()
    {
        using var response = await App.CreateClient().GetAsync(new Uri("/sync/state", UriKind.Relative)).ConfigureAwait(false);
        using var state = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        return state.RootElement.GetProperty("outbox").GetString();
    }

    private async Task<List<string?>> Withdrawn()
    {
        using var response = await Post("query { discover { meetings { withdrawnNotes { notes { sha256 } } } } }", SyncKey).ConfigureAwait(false);
        Assert.That(ErrorCodes(response), Is.Empty, response.RootElement.ToString());
        return response.RootElement.GetProperty("data").GetProperty("discover").GetProperty("meetings").GetProperty("withdrawnNotes").GetProperty("notes")
            .EnumerateArray()
            .Select(n => n.GetProperty("sha256").GetString())
            .ToList();
    }

    /// <summary>Discards the meeting once it can be: the health train may be summarizing it just then.</summary>
    private async Task<string?> Discard(string sha)
    {
        (string? State, string? Problem) answer = default;
        for (var i = 0; i < 120; i++)
        {
            answer = await Do("discardMeeting", $"{{ sha256: \"{sha}\" }}", UserKey).ConfigureAwait(false);
            if (answer.Problem is null)
                break;
            await Task.Delay(250).ConfigureAwait(false);
        }
        return answer.State;
    }

    private async Task<string> CreateProject(string name)
    {
        using var response = await Post($"mutation {{ dispatch {{ createProject(input: {{ name: \"{name}\" }}) {{ output {{ key problem }} }} }} }}", UserKey).ConfigureAwait(false);
        Assert.That(ErrorCodes(response), Is.Empty, response.RootElement.ToString());
        return response.RootElement.GetProperty("data").GetProperty("dispatch").GetProperty("createProject").GetProperty("output").GetProperty("key").GetString() ?? "";
    }

    private async Task<int> Export()
    {
        var scope = App.Services.CreateAsyncScope();
        await using var _ = scope.ConfigureAwait(false);
        return (await scope.ServiceProvider.GetRequiredService<IExportNotesTrain>().Run(new ExportNotesInput()).ConfigureAwait(false)).Offered;
    }

    private async Task<Dictionary<string, (int Version, string Hash, string FileName)>> Pending()
    {
        using var response = await Post("query { discover { meetings { pendingNotes { notes { sha256 version hash fileName } } } } }", SyncKey).ConfigureAwait(false);
        Assert.That(ErrorCodes(response), Is.Empty, response.RootElement.ToString());
        return response.RootElement.GetProperty("data").GetProperty("discover").GetProperty("meetings").GetProperty("pendingNotes").GetProperty("notes")
            .EnumerateArray()
            .ToDictionary(
                n => n.GetProperty("sha256").GetString() ?? "",
                n => (n.GetProperty("version").GetInt32(), n.GetProperty("hash").GetString() ?? "", n.GetProperty("fileName").GetString() ?? ""),
                StringComparer.Ordinal
            );
    }

    private async Task<string> SendBack(string sha, string text)
    {
        Directory.CreateDirectory(Path.Combine(_root, "notes-in"));
        await File.WriteAllTextAsync(Path.Combine(_root, "notes-in", sha), text).ConfigureAwait(false);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    private WebApplicationFactory<Program> App => _app ?? throw new InvalidOperationException("Not started.");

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
            now = await StateOf(sha).ConfigureAwait(false);
            if (!string.Equals(now, state, StringComparison.Ordinal))
                await Task.Delay(250).ConfigureAwait(false);
        }
        return now;
    }

    private async Task<string?> StateOf(string sha) =>
        (await Timeline().ConfigureAwait(false))
            .GetProperty("meetings")
            .EnumerateArray()
            .Where(m => string.Equals(m.GetProperty("sha256").GetString(), sha, StringComparison.Ordinal))
            .Select(m => m.GetProperty("state").GetString())
            .FirstOrDefault();

    private async Task<JsonElement> Timeline()
    {
        using var response = await Post("query { discover { meetings { timeline { model meetings { sha256 state gist title notes tags } projects { name } } } } }", UserKey).ConfigureAwait(false);
        Assert.That(ErrorCodes(response), Is.Empty, response.RootElement.ToString());
        return response.RootElement.GetProperty("data").GetProperty("discover").GetProperty("meetings").GetProperty("timeline").Clone();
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
