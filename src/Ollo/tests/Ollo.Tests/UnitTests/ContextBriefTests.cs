using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Ollo.Audio;
using Ollo.Context;
using Ollo.Context.GitHub;
using Ollo.Live;
using Ollo.Live.Agenda;

namespace Ollo.Tests.UnitTests;

/// <summary>
/// What waits on you, before a meeting and at its start: GitHub's reviews, your pull requests and your issues, every
/// source's put together (one failing doesn't stop the others), and the live agenda's "Waiting on you", marked once named.
/// </summary>
[TestFixture]
public class ContextBriefTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);
    private static readonly ContextRef Pr = new("acme", "WidgetShop", 238);

    private const string Searches = """
        { "data": {
          "reviews": { "nodes": [
            { "number": 238, "title": "Fix the sign-up form", "url": "https://github.com/x/238", "updatedAt": "2026-12-02T10:00:00Z",
              "repository": { "nameWithOwner": "acme/WidgetShop" }, "author": { "login": "sam" } },
            { "number": 5, "title": "Someone else's", "url": "u", "updatedAt": "2026-12-02T10:00:00Z", "repository": { "nameWithOwner": "elsewhere/thing" }, "author": { "login": "x" } }
          ] },
          "mine": { "nodes": [
            { "number": 240, "title": "Sent back", "url": "u240", "updatedAt": "2026-12-01T10:00:00Z", "reviewDecision": "CHANGES_REQUESTED",
              "repository": { "nameWithOwner": "acme/WidgetShop" }, "commits": { "nodes": [ { "commit": { "statusCheckRollup": { "state": "FAILURE" } } } ] } },
            { "number": 241, "title": "Red", "url": "u241", "updatedAt": "2026-12-01T09:00:00Z", "reviewDecision": "REVIEW_REQUIRED",
              "repository": { "nameWithOwner": "acme/Widgets" }, "commits": { "nodes": [ { "commit": { "statusCheckRollup": { "state": "ERROR" } } } ] } },
            { "number": 242, "title": "Fine", "url": "u242", "updatedAt": "2026-12-01T08:00:00Z", "reviewDecision": "APPROVED",
              "repository": { "nameWithOwner": "acme/WidgetShop" }, "commits": { "nodes": [ { "commit": { "statusCheckRollup": { "state": "SUCCESS" } } } ] } }
          ] },
          "assigned": { "nodes": [
            { "number": 230, "title": "Zip code lost", "url": "u230", "updatedAt": "2026-11-30T10:00:00Z", "repository": { "nameWithOwner": "Acme/WidgetShop" } }
          ] }
        } }
        """;

    [Test]
    public async Task GitHub_SaysWhatWaitsOnYou_InOneRequest_ForItsOwners()
    {
        var asked = new List<JsonObject?>();
        using var github = GitHub("acme", asked);

        var items = await github.Brief(BriefAsk.Everything, CancellationToken.None);

        Assert.That(items.Select(i => (i.Kind, i.Ref?.ToString(), i.Why)), Is.EqualTo(new[]
        {
            (BriefKinds.Review, (string?)"acme/WidgetShop#238", "sam asked for your review"),
            (BriefKinds.Changes, "acme/WidgetShop#240", "changes asked for, and checks failing"),
            (BriefKinds.Failing, "acme/Widgets#241", "checks failing"),
            (BriefKinds.Assigned, "Acme/WidgetShop#230", "assigned to you"),
        }), "another owner's is left out, and a pull request approved and passing waits on nobody");
        Assert.That(asked, Has.Count.EqualTo(1));
        Assert.That(asked[0]?["variables"]?["reviews"]?.GetValue<string>(), Does.Contain("review-requested:@me"));
        Assert.That(asked[0]?["variables"]?["assigned"]?.GetValue<string>(), Does.Contain("assignee:@me"));
    }

    [Test]
    public async Task GitHub_LimitsItsBrief_ToTheRepositoriesAsked()
    {
        using var github = GitHub(owners: "", []);

        var items = await github.Brief(new BriefAsk(["acme/Widgets", "elsewhere/THING"]), CancellationToken.None);

        Assert.That(items.Select(i => i.Ref?.ToString()), Is.EqualTo(new[] { "elsewhere/thing#5", "acme/Widgets#241" }));
    }

    [Test]
    public async Task TheBrief_IsEverySourcesTogether_ByKind_AndTheSameThingOnce()
    {
        var github = new FakeSource("github", "GitHub",
        [
            Item("github", BriefKinds.Assigned, Pr with { Number = 230 }, at: 1),
            Item("github", BriefKinds.Review, Pr, at: 2),
        ]);
        var tracker = new FakeSource("server:tracker.example.org", "Tracker",
        [
            Item("server:tracker.example.org", BriefKinds.Review, Pr with { Owner = "Acme" }, at: 5),
            Item("server:tracker.example.org", BriefKinds.Question, Pr with { Number = 230 }, at: 3),
            Item("server:tracker.example.org", BriefKinds.Review, Pr with { Number = 250 }, at: 4),
        ]);

        var brief = await Sources(github, tracker).Brief(BriefAsk.Everything, CancellationToken.None);

        Assert.That(brief.Sources, Is.EqualTo(new[] { "github", "server:tracker.example.org" }));
        Assert.That(brief.Items.Select(i => (i.Source, i.Kind, i.Ref?.Number)), Is.EqualTo(new[]
        {
            ("server:tracker.example.org", BriefKinds.Review, (int?)250),
            ("github", BriefKinds.Review, 238),
            ("server:tracker.example.org", BriefKinds.Question, 230),
            ("github", BriefKinds.Assigned, 230),
        }), "reviews first, newest first; the same review of #238 once, GitHub's");
        Assert.That(brief.Problems, Is.Empty);
    }

    [Test]
    public async Task ASourceThatFails_IsNamed_AndTheOthersStillAnswer_AndOneNotSetUpIsNeverAsked()
    {
        var off = new FakeSource("off", "Off", [], configured: false);
        var broken = new FakeSource("broken", "Broken", [], fails: true);
        var github = new FakeSource("github", "GitHub", [Item("github", BriefKinds.Review, Pr, at: 1)]);
        var noBriefs = new CardsOnly();

        var brief = await Sources(off, broken, noBriefs, github).Brief(BriefAsk.Everything, CancellationToken.None);

        Assert.That(off.Asked, Is.Zero);
        Assert.That(brief.Sources, Is.EqualTo(new[] { "broken", "github" }), "a source with no brief isn't one of them");
        Assert.That(brief.Problems, Is.EqualTo(new[] { new BriefProblem("broken", "Broken", ContextProblems.Failed) }));
        Assert.That(brief.Items.Select(i => i.Source), Is.EqualTo(new[] { "github" }));
    }

    [Test]
    public async Task TheBrief_IsKeptAWhile_UnlessAskedFresh()
    {
        var github = new FakeSource("github", "GitHub", [Item("github", BriefKinds.Review, Pr, at: 1)]);
        var sources = Sources(github);

        await sources.Brief(BriefAsk.Everything, CancellationToken.None);
        await sources.Brief(new BriefAsk([]), CancellationToken.None);
        await sources.Brief(new BriefAsk(["acme/WidgetShop"]), CancellationToken.None);
        await sources.Brief(BriefAsk.Everything, CancellationToken.None, fresh: true);

        Assert.That(github.Asked, Is.EqualTo(3), "the same ask is read once; another ask, or a fresh one, again");
    }

    [Test]
    public async Task WithNoSourceThatGivesBriefs_ThereIsNone()
    {
        var brief = await Sources(new CardsOnly()).Brief(BriefAsk.Everything, CancellationToken.None);

        Assert.That((brief.Sources.Count, brief.Items.Count), Is.EqualTo((0, 0)));
    }

    [Test]
    public async Task TheLiveAgenda_ShowsWhatWaitsOnYou_AtTheStart_AndMarksItOnceNamed()
    {
        var github = new FakeSource("github", "GitHub", [Item("github", BriefKinds.Review, Pr, at: 1), Item("github", BriefKinds.Assigned, Pr with { Number = 230 }, at: 1)]);
        var sources = Sources(github);
        var agenda = new LiveAgenda();

        await LiveContext.Brief(agenda, sources, _ => Task.FromResult(false), CancellationToken.None);
        var before = agenda.View(t => t, Now, []).Waiting;
        var id = await LiveContext.Add(agenda, sources, Pr with { Owner = "Acme" }, "PR 238", at: 30, CancellationToken.None);
        var after = agenda.View(t => t, Now, []).Waiting;

        Assert.That(before.Select(w => (w.Ref, w.Discussed)), Is.EqualTo(new[] { ((string?)"acme/WidgetShop#238", false), ("acme/WidgetShop#230", false) }));
        Assert.That(after.Select(w => (w.Discussed, w.Item)), Is.EqualTo(new[] { (true, id), (false, (string?)null) }), "named: discussed, with a link to its card");
        Assert.That(agenda.WaitingToRead().Due, Is.False, "read once a meeting");

        agenda.Judge(id ?? "", keep: false);
        Assert.That(agenda.View(t => t, Now, []).Waiting[0], Has.Property(nameof(AgendaWaiting.Discussed)).True.And.Property(nameof(AgendaWaiting.Item)).Null);
    }

    [Test]
    public async Task InAProjectThatKeepsLocal_NothingIsAsked_OrShown()
    {
        var github = new FakeSource("github", "GitHub", [Item("github", BriefKinds.Review, Pr, at: 1)]);
        var sources = Sources(github);
        var agenda = new LiveAgenda();
        await LiveContext.Brief(agenda, sources, _ => Task.FromResult(false), CancellationToken.None);

        agenda.Apply(new AgendaSettings { ProjectKey = "secret", SetsProject = true });
        Assert.That(agenda.View(t => t, Now, []).Waiting, Is.Empty, "filed elsewhere: read again");
        await LiveContext.Brief(agenda, sources, project => Task.FromResult(string.Equals(project, "secret", StringComparison.Ordinal)), CancellationToken.None);

        Assert.That(github.Asked, Is.EqualTo(1));
        Assert.That(agenda.View(t => t, Now, []).Waiting, Is.Empty);
        Assert.That(agenda.WaitingToRead().Due, Is.False);
    }

    [Test]
    public async Task ABriefWithAFailedSource_IsReadAgainLater()
    {
        var broken = new FakeSource("broken", "Broken", [], fails: true);
        var agenda = new LiveAgenda();

        await LiveContext.Brief(agenda, Sources(broken), _ => Task.FromResult(false), CancellationToken.None);

        Assert.That(agenda.WaitingToRead().Due, Is.True);
    }

    private static BriefItem Item(string source, string kind, ContextRef target, int at) =>
        new() { Source = source, SourceName = source, Kind = kind, Ref = target, Title = target.ToString(), Why = "why", At = Now.AddHours(at) };

    private static GitHubSource GitHub(string owners, List<JsonObject?> asked)
    {
        var handler = new Answering(async request =>
        {
            asked.Add(request.Content is null ? null : JsonNode.Parse(await request.Content.ReadAsStringAsync().ConfigureAwait(false))?.AsObject());
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Searches, Encoding.UTF8, "application/json") };
        });
        return new GitHubSource(new GitHubContextOptions { Token = "t", Owners = owners }, handler);
    }

    private static ContextSources Sources(params IContextSource[] sources) =>
        new(sources, Options.Create(new OlloOptions()), TimeProvider.System, NullLogger<ContextSources>.Instance);

    private sealed class Answering(Func<HttpRequestMessage, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => answer(request);
    }

    private class CardsOnly : IContextSource
    {
        public virtual string Key => "cards";

        public virtual string Name => "Cards";

        public virtual bool Configured => true;

        public Task<ContextSourceState> State(CancellationToken ct) => Task.FromResult(new ContextSourceState { Key = Key, Name = Name, Configured = Configured });

        public Task<IReadOnlyList<KnownRepository>> Repositories(CancellationToken ct) => Task.FromResult<IReadOnlyList<KnownRepository>>([]);

        public Task<ContextFacet> Look(ContextRef target, CancellationToken ct) => Task.FromResult(ContextFacet.Missing(this, ContextProblems.NotFound));
    }

    private sealed class FakeSource(string key, string name, IReadOnlyList<BriefItem> items, bool configured = true, bool fails = false) : CardsOnly, IGivesBriefs
    {
        public int Asked { get; private set; }

        public override string Key => key;

        public override string Name => name;

        public override bool Configured => configured;

        public Task<IReadOnlyList<BriefItem>> Brief(BriefAsk ask, CancellationToken ct)
        {
            Asked++;
            if (fails)
                throw new HttpRequestException("down");
            return Task.FromResult<IReadOnlyList<BriefItem>>(items.Where(i => ask.Wants(i.Ref?.Repository)).ToList());
        }
    }
}
