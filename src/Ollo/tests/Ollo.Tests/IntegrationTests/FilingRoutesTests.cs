using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ollo.Context;
using Ollo.Live.Agenda;

namespace Ollo.Tests.IntegrationTests;

/// <summary>
/// Filing a meeting's action items and decisions out, through the routes the page uses: only when asked, once per
/// source, recorded where the page shows it (a live item's agenda entry, a saved meeting's entry), and never from a
/// Keep-local project.
/// </summary>
[TestFixture]
public class FilingRoutesTests
{
    private LiveHost? _host;
    private FakeFiler _filer = new();

    private LiveHost Host => _host ?? throw new InvalidOperationException("Not started.");

    [SetUp]
    public void Start()
    {
        _filer = new FakeFiler();
        _host = new LiveHost(source: _filer);
    }

    [TearDown]
    public async ValueTask Stop()
    {
        if (_host is not null)
            await _host.DisposeAsync().ConfigureAwait(false);
        _host = null;
    }

    [Test]
    public async Task ASavedMeetingsActionItem_IsFiledOnce_AndRecordedWithTheMeeting()
    {
        var project = await Host.ProjectWithAMeeting("filing").ConfigureAwait(false);
        var sha = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("filing")));
        Assert.That(_filer.Filed, Is.Empty, "nothing is filed by itself");

        var (status, options) = await Post($"/meetings/{sha}/filing", new { kind = "action", text = "send the notes" }).ConfigureAwait(false);
        Assert.That(status, Is.EqualTo(200), options.ToString());
        Assert.That(options.GetProperty("title").GetString(), Is.EqualTo("Send the notes"));
        Assert.That(options.GetProperty("repositories").EnumerateArray().Select(r => r.GetString()), Does.Contain("acme/web"));
        var choice = options.GetProperty("options").EnumerateArray().Single(o => string.Equals(o.GetProperty("how").GetString(), "issue", StringComparison.Ordinal));
        Assert.That(choice.GetProperty("body").GetString(), Does.Contain("Action item: Send the notes").And.Contain("Owner: You").And.Contain("recorded with Ollo"));

        var file = new { kind = "action", text = "Send the notes", source = "fake", how = "issue", target = "acme/web", title = "Send the notes today" };
        var (filedStatus, filed) = await Post($"/meetings/{sha}/file", file).ConfigureAwait(false);
        Assert.That(filedStatus, Is.EqualTo(200), filed.ToString());
        Assert.That(filed.GetProperty("filed").GetProperty("url").GetString(), Is.EqualTo("https://tracker.example.com/1"));
        Assert.That(_filer.Filed.Single().Title, Is.EqualTo("Send the notes today"));
        Assert.That(_filer.Filed.Single().Meeting, Is.EqualTo("Fake meeting title"), "the summary's title while the meeting has none of yours");

        using var listed = await Host.Client().GetAsync(new Uri($"/meetings/{sha}/filed", UriKind.Relative)).ConfigureAwait(false);
        var all = (await listed.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("filed");
        Assert.That(all.EnumerateArray().Select(f => (f.GetProperty("kind").GetString(), f.GetProperty("source").GetString(), f.GetProperty("url").GetString())),
            Is.EqualTo(new[] { ("action", "fake", "https://tracker.example.com/1") }));

        Assert.That((await Post($"/meetings/{sha}/file", file).ConfigureAwait(false)).Status, Is.EqualTo(409), "not filed twice");
        var (_, again) = await Post($"/meetings/{sha}/filing", new { kind = "action", text = "Send the notes" }).ConfigureAwait(false);
        Assert.That(again.GetProperty("options").GetArrayLength(), Is.Zero, "a source it went to isn't offered again");
        Assert.That(again.GetProperty("filed").GetArrayLength(), Is.EqualTo(1));

        Assert.That((await Post($"/meetings/{sha}/filing", new { kind = "action", text = "Not in the notes" }).ConfigureAwait(false)).Status, Is.EqualTo(404));
        await Host.Do("setKeepLocal", $"{{ key: \"{project}\", keepLocal: true }}", LiveHost.UserKey).ConfigureAwait(false);
        var (local, problem) = await Post($"/meetings/{sha}/file", file with { text = "Ship it", kind = "decision", how = "comment", target = "acme/web#7" }).ConfigureAwait(false);
        Assert.That((local, problem.GetProperty("problem").GetString()), Is.EqualTo((409, "KEEPS_LOCAL")));
        Assert.That(_filer.Filed, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task ALiveAction_IsFiledOnce_AndShowsItsLink()
    {
        var (id, session) = await Host.Record().ConfigureAwait(false);
        var item = session.Agenda.Add(new AgendaEntry
        {
            Id = "", Kind = AgendaKinds.Action, Text = "I'll send the notes tonight", Status = "You", Probability = 1, At = 3,
            Lines = "[0:02] Call: Who sends the notes?\n[0:03] You: I'll send the notes tonight",
        });

        var (status, options) = await Post($"/live/{id}/agenda/{item}/filing", new { meeting = "Weekly sync" }).ConfigureAwait(false);
        Assert.That(status, Is.EqualTo(200), options.ToString());
        Assert.That(options.GetProperty("meeting").GetString(), Is.EqualTo("Weekly sync"));
        Assert.That(options.GetProperty("options")[0].GetProperty("body").GetString(), Does.Contain("> [0:03] You: I'll send the notes tonight"));

        var wrong = await Post($"/live/{id}/agenda/{item}/file", new { source = "fake", how = "issue", target = "acme/web#3", title = "T" }).ConfigureAwait(false);
        Assert.That(wrong.Status, Is.EqualTo(400), "a new issue goes in a repository, not on an issue");
        var untitled = await Post($"/live/{id}/agenda/{item}/file", new { source = "fake", how = "issue", target = "acme/web", title = " " }).ConfigureAwait(false);
        Assert.That(untitled.Status, Is.EqualTo(400));
        var jira = await Post($"/live/{id}/agenda/{item}/file", new { source = "fake", how = "issue", target = "jira/WID", title = "T" }).ConfigureAwait(false);
        Assert.That((jira.Status, jira.Answer.GetProperty("problem").GetString()), Is.EqualTo((400, "BAD_TARGET")), "a Jira project is filed to only by Jira");

        var file = new { source = "fake", how = "issue", target = "acme/web", title = "Send the notes", meeting = "Weekly sync" };
        var (filedStatus, answer) = await Post($"/live/{id}/agenda/{item}/file", file).ConfigureAwait(false);
        Assert.That(filedStatus, Is.EqualTo(200), answer.ToString());
        var filed = answer.GetProperty("agenda").GetProperty("actions")[0].GetProperty("filed").EnumerateArray().Single();
        Assert.That((filed.GetProperty("url").GetString(), filed.GetProperty("target").GetString()), Is.EqualTo(("https://tracker.example.com/1", "acme/web")));

        Assert.That((await Post($"/live/{id}/agenda/{item}/file", file).ConfigureAwait(false)).Status, Is.EqualTo(409));
        Assert.That((await Post($"/live/{id}/agenda/nope/filing", new { }).ConfigureAwait(false)).Status, Is.EqualTo(404));
        Assert.That(_filer.Filed, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task ARecordingInAKeepLocalProject_FilesNothing()
    {
        var project = await Host.CreateProject("Private").ConfigureAwait(false);
        await Host.Do("setKeepLocal", $"{{ key: \"{project}\", keepLocal: true }}", LiveHost.UserKey).ConfigureAwait(false);
        var (id, session) = await Host.Record().ConfigureAwait(false);
        await Host.Set(id, new { projectKey = project }).ConfigureAwait(false);
        var item = session.Agenda.Add(new AgendaEntry { Id = "", Kind = AgendaKinds.Decision, Text = "We ship Friday", Status = AgendaKinds.Found, Probability = 1 });

        var (status, options) = await Post($"/live/{id}/agenda/{item}/filing", new { }).ConfigureAwait(false);
        var (fileStatus, _) = await Post($"/live/{id}/agenda/{item}/file", new { source = "fake", how = "comment", target = "acme/web#3" }).ConfigureAwait(false);

        Assert.That((status, options.GetProperty("problem").GetString()), Is.EqualTo((409, "KEEPS_LOCAL")));
        Assert.That(fileStatus, Is.EqualTo(409));
        Assert.That(_filer.Filed, Is.Empty);
    }

    [Test]
    public async Task AKeepLocalRecordingsCard_IsNeverLookedUp_OnlyItsPastShows()
    {
        var project = await Host.CreateProject("Private").ConfigureAwait(false);
        await Host.Do("setKeepLocal", $"{{ key: \"{project}\", keepLocal: true }}", LiveHost.UserKey).ConfigureAwait(false);
        var (id, _) = await Host.Record().ConfigureAwait(false);
        await Host.Set(id, new { projectKey = project }).ConfigureAwait(false);

        var (status, answer) = await Post($"/live/{id}/context", new { @ref = "acme/web#3" }).ConfigureAwait(false);

        Assert.That(status, Is.EqualTo(200), answer.ToString());
        var card = answer.GetProperty("agenda").GetProperty("context").EnumerateArray().Single();
        Assert.That(card.GetProperty("status").GetString(), Is.EqualTo(AgendaKinds.Local));
        Assert.That(card.GetProperty("past").GetArrayLength(), Is.Zero);
        var item = card.GetProperty("id").GetString();
        var (refresh, problem) = await Post($"/live/{id}/context/{item}/refresh", new { }).ConfigureAwait(false);
        Assert.That((refresh, problem.GetProperty("problem").GetString()), Is.EqualTo((409, "KEEPS_LOCAL")));
        var (answered, _) = await Post($"/live/{id}/context/{item}/answer", new { source = "fake", answer = "Yes" }).ConfigureAwait(false);
        Assert.That(answered, Is.EqualTo(409));
        Assert.That(_filer.Looks, Is.Zero, "nothing about it leaves this Mac, not even the reference");
    }

    [Test]
    public async Task ACardOutsideKeepLocal_IsLookedUp()
    {
        var (id, _) = await Host.Record().ConfigureAwait(false);

        var (status, answer) = await Post($"/live/{id}/context", new { @ref = "acme/web#3" }).ConfigureAwait(false);

        Assert.That(status, Is.EqualTo(200), answer.ToString());
        Assert.That(answer.GetProperty("agenda").GetProperty("context")[0].GetProperty("status").GetString(), Is.Not.EqualTo(AgendaKinds.Local));
        Assert.That(_filer.Looks, Is.EqualTo(1));
    }

    private async Task<(int Status, JsonElement Answer)> Post(string path, object body)
    {
        using var response = await Host.Client().PostAsJsonAsync(path, body).ConfigureAwait(false);
        var text = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        using var doc = JsonDocument.Parse(text.Length == 0 ? "{}" : text);
        return ((int)response.StatusCode, doc.RootElement.Clone());
    }

    /// <summary>A source that takes work as GitHub does (an issue in a repository, a comment on a reference), and keeps what it was sent.</summary>
    private sealed class FakeFiler : IContextSource, IFilesWork
    {
        public List<WorkToFile> Filed { get; } = [];

        public string Key => "fake";

        public string Name => "Fake tracker";

        public bool Configured => true;

        public Task<ContextSourceState> State(CancellationToken ct) => Task.FromResult(new ContextSourceState { Key = Key, Name = Name, Configured = true });

        public Task<IReadOnlyList<KnownRepository>> Repositories(CancellationToken ct) => Task.FromResult<IReadOnlyList<KnownRepository>>([new KnownRepository("acme", "web")]);

        /// <summary>How many times a reference was looked up.</summary>
        public int Looks { get; private set; }

        public Task<ContextFacet> Look(ContextRef target, CancellationToken ct)
        {
            Looks++;
            return Task.FromResult(ContextFacet.Missing(this, ContextProblems.NotFound));
        }

        public Task<IReadOnlyList<FilingOption>> Offers(string kind, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<FilingOption>>(
                kind is WorkKinds.Action ? [new FilingOption("issue", "New issue", OnRef: false, Titled: true), new FilingOption("comment", "Comment", OnRef: true, Titled: false)] : [new FilingOption("comment", "Comment", OnRef: true, Titled: false)]
            );

        public Task<FiledWork> File(WorkToFile work, CancellationToken ct)
        {
            lock (Filed)
                Filed.Add(work);
            return Task.FromResult(new FiledWork
            {
                Url = $"https://tracker.example.com/{Filed.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)}", Title = work.Title, Source = Key, SourceName = Name, How = work.How,
                Target = work.Target.ToString(),
            });
        }
    }
}
