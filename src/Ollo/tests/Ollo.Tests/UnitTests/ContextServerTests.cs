using System.Globalization;
using System.Net;
using System.Text;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Ollo.Context;
using Ollo.Context.Servers;
using Ollo.Live;
using Ollo.Live.Agenda;
using Ollo.Tests.IntegrationTests;

namespace Ollo.Tests.UnitTests;

/// <summary>
/// A context server, against a fake one that speaks the protocol (docs/context-servers.md): discovery, the device
/// sign-in and its polling, the refresh token kept owner-only before Ollo counts as signed in, renewing on a refused
/// token, signing out, and what a card, a brief, an answer and filed work look like in its requests.
/// </summary>
[TestFixture]
public class ContextServerTests
{
    private static readonly ContextRef Issue = new("acme", "Widgets", 230);

    private string _data = "";
    private FakeTimeProvider _clock = new();

    [SetUp]
    public void MakeData()
    {
        _data = Directory.CreateTempSubdirectory("ollo-servers-").FullName;
        _clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 3, 9, 0, 0, TimeSpan.Zero));
    }

    [TearDown]
    public void RemoveData() => Directory.Delete(_data, recursive: true);

    private string KeptFile => Path.Combine(_data, "connections", "servers", "tracker.example.org.json");

    // -- Discovery -----------------------------------------------------------------------------------------------------

    [Test]
    public async Task ItIsNamedByItsHost_UntilDiscoverySaysItsName()
    {
        var server = new FakeServer();
        using var source = Source(server);

        Assert.That((source.Key, source.Name, source.Configured, source.CanSignIn), Is.EqualTo(("server:tracker.example.org", "tracker.example.org", false, true)));
        var state = await source.State(CancellationToken.None).ConfigureAwait(false);

        Assert.That((state.Name, source.Name, state.SignsIn, state.Where), Is.EqualTo(("Tracker", "Tracker", true, "tracker.example.org")));
        Assert.That(state.Problem, Does.StartWith("Not signed in"));
        Assert.That(server.Asked.Single().Path, Is.EqualTo("/ollo/v1"));
        Assert.That(server.Asked.Single().Bearer, Is.Null, "discovery takes no sign-in");
    }

    [TestCase("https://Tracker.Example.org/", "server:tracker.example.org")]
    [TestCase("https://tracker.example.org:443", "server:tracker.example.org")]
    [TestCase("https://tracker.example.org:8443", "server:tracker.example.org:8443")]
    [TestCase("http://localhost:5410", "server:localhost:5410")]
    public void ItsKey_IsItsHost_WithAPortThatIsntTheSchemes(string url, string key)
    {
        using var source = new ContextServer(new ContextServerOptions { Url = url }, _data, _clock, NullLogger.Instance, new FakeServer());

        Assert.That(source.Key, Is.EqualTo(key));
    }

    [Test]
    public void EachServer_IsSetByItsNumber()
    {
        var config = new Microsoft.Extensions.Configuration.ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal) { ["Ollo:Context:Servers:0:Url"] = "https://tracker.example.org", ["Ollo:Context:Servers:1:Url"] = "http://localhost:5410" })
            .Build();
        var options = new Ollo.Audio.OlloOptions();

        config.GetSection("Ollo").Bind(options);
        using var servers = new ContextServerList(options.Context.Servers, _data, _clock, NullLoggerFactory.Instance);

        Assert.That(servers.Servers.Select(s => s.Key), Is.EqualTo(new[] { "server:tracker.example.org", "server:localhost:5410" }));
    }

    [Test]
    public async Task AnAddressThatCantBeUsed_SaysWhy_AndIsNeverAsked()
    {
        var server = new FakeServer();
        using var source = new ContextServer(new ContextServerOptions { Url = "http://tracker.example.org" }, _data, _clock, NullLogger.Instance, server);

        var state = await source.State(CancellationToken.None).ConfigureAwait(false);

        Assert.That((state.Configured, state.SignsIn), Is.EqualTo((false, false)));
        Assert.That(state.Problem, Does.Contain("plain HTTP"));
        Assert.That(server.Asked, Is.Empty);
    }

    // -- Signing in ----------------------------------------------------------------------------------------------------

    [Test]
    public async Task SigningIn_PollsAtItsInterval_FiveSecondsMoreAfterSlowDown_AndKeepsTheRefreshTokenFirst()
    {
        var server = new FakeServer();
        server.Polls.Enqueue("authorization_pending");
        server.Polls.Enqueue("slow_down");
        server.Polls.Enqueue("authorization_pending");
        using var source = Source(server);

        await source.StartSignIn(CancellationToken.None).ConfigureAwait(false);
        var signing = await source.State(CancellationToken.None).ConfigureAwait(false);
        Assert.That((signing.SigningIn?.Code, signing.SigningIn?.Link), Is.EqualTo(("ABCD-1234", "https://tracker.example.org/device?code=ABCD-1234")));
        Assert.That(server.Asked.Single(a => a.Path.EndsWith("/device", StringComparison.Ordinal)).Body?.ToJsonString(), Is.EqualTo("""{"client_id":"ollo"}"""));

        // Signed in only once the refresh token is on disk: never the one without the other.
        await Until(() => source.Configured, check: () => Assert.That(!source.Configured || File.Exists(KeptFile), Is.True, "signed in before the token was kept")).ConfigureAwait(false);

        var polls = server.Asked.Where(a => a.Path.EndsWith("/token", StringComparison.Ordinal)).ToList();
        Assert.That(polls, Has.Count.EqualTo(4));
        Assert.That(polls[0].Body?["grant_type"]?.GetValue<string>(), Is.EqualTo("urn:ietf:params:oauth:grant-type:device_code"));
        Assert.That(polls[0].Body?["device_code"]?.GetValue<string>(), Is.EqualTo("device-1"));
        var gaps = polls.Skip(1).Select((p, i) => (int)(p.At - polls[i].At).TotalSeconds).ToList();
        Assert.That(gaps, Is.EqualTo(new[] { 5, 10, 10 }), "every 5 s, then 10 after slow_down");
        Assert.That(File.GetUnixFileMode(KeptFile), Is.EqualTo(UnixFileMode.UserRead | UnixFileMode.UserWrite));
        Assert.That(await File.ReadAllTextAsync(KeptFile).ConfigureAwait(false), Does.Contain("refresh-1").And.Not.Contain("access-"), "only the refresh token is kept");
        var state = await source.State(CancellationToken.None).ConfigureAwait(false);
        Assert.That((state.SignedInAs, state.SigningIn, state.Problem), Is.EqualTo(("kim", (ContextSignIn?)null, (string?)null)));
        Assert.That(server.Asked.Single(a => string.Equals(a.Path, "/ollo/v1/me", StringComparison.Ordinal)).Bearer, Is.EqualTo("access-1"));
    }

    [TestCase("access_denied", "turned down")]
    [TestCase("expired_token", "ran out")]
    public async Task ASignInTurnedDownOrRunOut_Ends(string error, string said)
    {
        var server = new FakeServer();
        server.Polls.Enqueue("authorization_pending");
        server.Polls.Enqueue(error);
        using var source = Source(server);

        await source.StartSignIn(CancellationToken.None).ConfigureAwait(false);
        await Until(() => server.Asked.Where(a => a.Path.EndsWith("/token", StringComparison.Ordinal)).Take(3).Count() == 2).ConfigureAwait(false);
        await Task.Delay(100).ConfigureAwait(false);
        _clock.Advance(TimeSpan.FromMinutes(1));
        await Task.Delay(100).ConfigureAwait(false);

        var state = await source.State(CancellationToken.None).ConfigureAwait(false);
        Assert.That(state.Problem, Does.Contain(said));
        Assert.That((source.Configured, File.Exists(KeptFile)), Is.EqualTo((false, false)));
        Assert.That(server.Asked.Count(a => a.Path.EndsWith("/token", StringComparison.Ordinal)), Is.EqualTo(2), "no more asking");
    }

    [Test]
    public async Task ARefusedAccessToken_IsRenewedOnce_ThenSignInIsReported()
    {
        var server = new FakeServer();
        using var source = await SignedIn(server).ConfigureAwait(false);
        server.Refused.Add("access-1");

        var facet = await source.Look(Issue, CancellationToken.None).ConfigureAwait(false);

        Assert.That(facet.Problem, Is.Null);
        var refresh = server.Asked.Single(a => a.Body?["grant_type"]?.GetValue<string>() is "refresh_token");
        Assert.That(refresh.Body?["refresh_token"]?.GetValue<string>(), Is.EqualTo("refresh-1"));
        Assert.That(server.Asked[^1].Bearer, Is.EqualTo("access-2"));
        Assert.That(await File.ReadAllTextAsync(KeptFile).ConfigureAwait(false), Does.Contain("refresh-2"), "a new refresh token replaces the kept one");

        server.RefuseAll = true;
        var refused = await source.Look(Issue, CancellationToken.None).ConfigureAwait(false);

        Assert.That(refused.Problem, Is.EqualTo(ContextProblems.SignIn));
        Assert.That(server.Asked.Count(a => a.Body?["grant_type"]?.GetValue<string>() is "refresh_token"), Is.EqualTo(2), "renewed once more, not again and again");
        Assert.That(source.Configured, Is.True, "the refresh token still works: only the request was refused");
    }

    [Test]
    public async Task AKeptRefreshToken_SignsARestartIn_UntilTheServerNoLongerTakesIt()
    {
        var server = new FakeServer();
        using (await SignedIn(server).ConfigureAwait(false))
        {
        }

        using (var restarted = Source(server))
        {
            Assert.That(restarted.Configured, Is.True, "the token on disk signs a restarted Ollo in");
            Assert.That((await restarted.Look(Issue, CancellationToken.None).ConfigureAwait(false)).Problem, Is.Null);
            Assert.That((await restarted.State(CancellationToken.None).ConfigureAwait(false)).SignedInAs, Is.EqualTo("kim"));
        }

        server.RefreshRefused = true;
        using var signedOut = Source(server);
        var facet = await signedOut.Look(Issue, CancellationToken.None).ConfigureAwait(false);

        Assert.That(facet.Problem, Is.EqualTo(ContextProblems.SignIn));
        Assert.That((signedOut.Configured, File.Exists(KeptFile)), Is.EqualTo((false, false)));
        Assert.That((await signedOut.State(CancellationToken.None).ConfigureAwait(false)).Problem, Does.Contain("Sign in again"));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task SigningOut_RevokesTheRefreshToken_AndDeletesIt_EvenWhenRevokingFails(bool revokeFails)
    {
        var server = new FakeServer { RevokeFails = revokeFails };
        using var source = await SignedIn(server).ConfigureAwait(false);

        await source.SignOut(CancellationToken.None).ConfigureAwait(false);

        var revoke = server.Asked.Single(a => a.Path.EndsWith("/revoke", StringComparison.Ordinal));
        Assert.That(revoke.Body?.ToJsonString(), Is.EqualTo("""{"token":"refresh-1"}"""));
        Assert.That((source.Configured, File.Exists(KeptFile)), Is.EqualTo((false, false)));
        Assert.That((await source.Look(Issue, CancellationToken.None).ConfigureAwait(false)).Problem, Is.EqualTo(ContextProblems.SignIn));
    }

    // -- Reading -------------------------------------------------------------------------------------------------------

    [Test]
    public async Task AnItem_ShowsItsStateAndNotesAsGiven_AndItsQuestion()
    {
        var server = new FakeServer();
        using var source = await SignedIn(server).ConfigureAwait(false);

        var facet = await source.Look(Issue, CancellationToken.None).ConfigureAwait(false);

        Assert.That(server.Asked[^1].Path, Is.EqualTo("/ollo/v1/items/acme/Widgets/230"));
        Assert.That(server.Asked[^1].Bearer, Is.EqualTo("access-1"));
        Assert.That((facet.Source, facet.SourceName, facet.Kind, facet.Title, facet.State), Is.EqualTo(("server:tracker.example.org", "Tracker", "issue", "Keep the zip code between steps", "Review")));
        Assert.That(facet.Notes.Select(n => (n.Label, n.Text, n.Url)), Is.EqualTo(new[] { ("Decided", "Keep it in the session", (string?)null), ("Linked", "acme/Widgets#238", "https://tracker.example.org/238") }));
        var question = facet.Question ?? throw new AssertionException("no question");
        Assert.That((question.Id, question.Asker, question.Text, question.Parts.Count, question.Answers), Is.EqualTo(("q-1", "design review", "Where should the zip code live?", 0, 1)));
        Assert.That(question.Options.Select(o => (o.Label, o.Description, o.Recommended)), Is.EqualTo(new[] { ("Session", (string?)"Lost when the tab closes", true), ("Cookie", null, false) }));
        Assert.That((await source.Look(new ContextRef("acme", "Widgets", 999), CancellationToken.None).ConfigureAwait(false)).Problem, Is.EqualTo(ContextProblems.NotFound));
    }

    [Test]
    public async Task ItsRepositories_AreNamedAsSaid()
    {
        var server = new FakeServer();
        using var source = await SignedIn(server).ConfigureAwait(false);

        var repositories = await source.Repositories(CancellationToken.None).ConfigureAwait(false);

        Assert.That(repositories.Select(r => (r.Repository, string.Join(',', r.Spoken))), Is.EqualTo(new[] { ("acme/Widgets", "widgets app"), ("acme/Gadgets", "") }));
    }

    [Test]
    public async Task AQuestionOfOneThing_IsAnsweredWithItsIdAsItCame()
    {
        var server = new FakeServer();
        using var source = await SignedIn(server).ConfigureAwait(false);
        var question = (await source.Look(Issue, CancellationToken.None).ConfigureAwait(false)).Question ?? throw new AssertionException("no question");

        await source.Answer(question, [ContextAnswer.Option("Session")], CancellationToken.None).ConfigureAwait(false);
        await source.Answer(question, [ContextAnswer.Words("Neither: the profile")], CancellationToken.None).ConfigureAwait(false);

        var answers = server.Asked.Where(a => a.Path.EndsWith("/answers", StringComparison.Ordinal)).Select(a => a.Body?.ToJsonString()).ToList();
        Assert.That(answers, Is.EqualTo(new[]
        {
            """{"question":"q-1","answers":[{"selected":["Session"],"other":null}]}""",
            """{"question":"q-1","answers":[{"selected":[],"other":"Neither: the profile"}]}""",
        }));
    }

    [Test]
    public async Task AQuestionOfSeveralParts_IsAnsweredPartByPart()
    {
        var server = new FakeServer { Question = FakeServer.Parts };
        using var source = await SignedIn(server).ConfigureAwait(false);
        var question = (await source.Look(Issue, CancellationToken.None).ConfigureAwait(false)).Question ?? throw new AssertionException("no question");

        Assert.That((question.Text, question.Options.Count, question.Parts.Count, question.Answers), Is.EqualTo(("2 questions", 0, 2, 2)));
        Assert.That((question.Parts[0].Header, question.Parts[1].MultiSelect), Is.EqualTo(("Storage", true)));
        await source.Answer(question, [ContextAnswer.Option("Cookie"), new ContextAnswer(["Sign-up", "Profile"], Other: null)], CancellationToken.None).ConfigureAwait(false);

        Assert.That(server.Asked[^1].Body?.ToJsonString(), Is.EqualTo("""{"question":"q-2","answers":[{"selected":["Cookie"],"other":null},{"selected":["Sign-up","Profile"],"other":null}]}"""));
        await Assert.ThrowsAsync<InvalidOperationException>(() => source.Answer(question, [ContextAnswer.Option("Cookie")], CancellationToken.None), "one answer for two parts").ConfigureAwait(false);
    }

    [Test]
    public async Task AQuestionThatChanged_IsRefused()
    {
        var server = new FakeServer { StaleAnswers = true };
        using var source = await SignedIn(server).ConfigureAwait(false);
        var question = (await source.Look(Issue, CancellationToken.None).ConfigureAwait(false)).Question ?? throw new AssertionException("no question");

        var refused = await Assert.ThrowsAsync<ContextServerRefusedException>(() => source.Answer(question, [ContextAnswer.Option("Session")], CancellationToken.None)).ConfigureAwait(false);

        Assert.That(refused?.Status, Is.EqualTo(409));
        Assert.That(refused?.Message, Does.Contain("changed or was answered"));
    }

    [Test]
    public async Task WithoutItsOptionalParts_NoneIsCalled()
    {
        var server = new FakeServer { Features = [] };
        using var source = await SignedIn(server).ConfigureAwait(false);

        var facet = await source.Look(Issue, CancellationToken.None).ConfigureAwait(false);

        Assert.That(facet.Question, Is.Null, "no questions: the item's question is left out");
        Assert.That(source.GivesBriefs, Is.False);
        Assert.That(await source.Brief(BriefAsk.Everything, CancellationToken.None).ConfigureAwait(false), Is.Empty);
        Assert.That(await source.Offers(WorkKinds.Action, CancellationToken.None).ConfigureAwait(false), Is.Empty);
        await Assert.ThrowsAsync<InvalidOperationException>(() => source.Answer(new ContextQuestion { Id = "q-1", Text = "?", Options = [] }, [ContextAnswer.Words("x")], CancellationToken.None)).ConfigureAwait(false);
        Assert.That(await source.Sessions(Issue, CancellationToken.None).ConfigureAwait(false), Is.Empty);
        await Assert.ThrowsAsync<InvalidOperationException>(() => source.Join("s-7", "Weekly", new DateOnly(2026, 12, 3), CancellationToken.None)).ConfigureAwait(false);
        Assert.That(server.Asked.Select(a => a.Path), Has.None.Matches<string>(p => p.Contains("/brief", StringComparison.Ordinal) || p.Contains("/filing", StringComparison.Ordinal) || p.Contains("/answers", StringComparison.Ordinal) || p.Contains("session", StringComparison.Ordinal)));
    }

    [Test]
    public async Task AnItemsSessions_AreListed_InOllosShapes_AndJoined_AndContributedTo_AsThePersonConfirmed()
    {
        var server = new FakeServer { Features = ["sessions"] };
        using var source = await SignedIn(server).ConfigureAwait(false);

        var sessions = await source.Sessions(Issue, CancellationToken.None).ConfigureAwait(false);
        var review = await source.Session("s-7", CancellationToken.None).ConfigureAwait(false);
        var participant = await source.Join("s-7", "Weekly sync", new DateOnly(2026, 12, 3), CancellationToken.None).ConfigureAwait(false);
        var url = await source.Contribute("s-7", new SessionContribution
        {
            Participant = participant, Kind = "decision", TargetType = "thread", TargetId = "t-1", Text = "Decided: keep the zip code in the session",
        }, CancellationToken.None).ConfigureAwait(false);
        await source.Leave("s-7", participant, CancellationToken.None).ConfigureAwait(false);

        Assert.That(sessions.Select(s => (s.Id, s.Shape, s.Name, s.Joinable)), Is.EqualTo(new[] { ("s-7", "review", "Review", true), ("s-8", "other", "Something new", false) }));
        Assert.That(review.Targets.Select(t => (t.Type, t.Id, t.State)), Is.EqualTo(new[] { ("thread", "t-1", "open"), ("question", "q-1", "open") }), "a target of a type Ollo doesn't know is left out");
        Assert.That(review.Targets[1].Options.Select(o => o.Label), Is.EqualTo(new[] { "Session" }));
        Assert.That(url, Is.EqualTo("https://tracker.example.org/sessions/7#c-9"));
        var sent = server.Asked.Where(a => string.Equals(a.Method, "POST", StringComparison.Ordinal) && a.Path.StartsWith("/ollo/v1/sessions/", StringComparison.Ordinal)).Select(a => (a.Path, a.Body?.ToJsonString())).ToList();
        Assert.That(sent, Is.EqualTo(new (string, string?)[]
        {
            ("/ollo/v1/sessions/s-7/join", """{"meeting":"Weekly sync","date":"2026-12-03"}"""),
            ("/ollo/v1/sessions/s-7/contributions", """{"participant":"p-3","kind":"decision","target":{"type":"thread","id":"t-1"},"text":"Decided: keep the zip code in the session","options":null}"""),
            ("/ollo/v1/sessions/s-7/leave", """{"participant":"p-3"}"""),
        }));
    }

    [Test]
    public async Task AContributionToSomethingClosedMeanwhile_IsRefused()
    {
        var server = new FakeServer { Features = ["sessions"], StaleAnswers = true };
        using var source = await SignedIn(server).ConfigureAwait(false);

        var refused = await Assert.ThrowsAsync<ContextServerRefusedException>(() => source.Contribute("s-7", new SessionContribution { Participant = "p-3", Kind = "comment", Text = "x" }, CancellationToken.None)).ConfigureAwait(false);

        Assert.That(refused?.Status, Is.EqualTo(409));
    }

    [Test]
    public async Task ItsBrief_IsForTheRepositoriesAsked_InOllosKinds()
    {
        var server = new FakeServer();
        using var source = await SignedIn(server).ConfigureAwait(false);

        var items = await source.Brief(new BriefAsk(["acme/Widgets", "acme/Gadgets"]), CancellationToken.None).ConfigureAwait(false);

        Assert.That(server.Asked[^1].Path, Is.EqualTo("/ollo/v1/brief?repo=acme/Widgets&repo=acme/Gadgets"));
        Assert.That(items.Select(i => (i.Kind, i.Ref?.ToString(), i.Title, i.Why)), Is.EqualTo(new[]
        {
            (BriefKinds.Review, (string?)"acme/Widgets#238", "Review the zip code fix", "kim asked you"),
            (BriefKinds.Other, (string?)null, "Plan the next release", "a kind Ollo doesn't have"),
        }), "another repository's is left out; an unknown kind is other; no number, no reference");
        Assert.That(items[0].At, Is.EqualTo(new DateTimeOffset(2026, 12, 2, 9, 0, 0, TimeSpan.Zero)));
        Assert.That((items[0].Source, items[0].SourceName), Is.EqualTo(("server:tracker.example.org", "Tracker")));
    }

    // -- Filing --------------------------------------------------------------------------------------------------------

    private static WorkToFile Work(string kind, string how, FilingTarget target, string text = "Keep the zip code in the session", string title = "") =>
        new()
        {
            Kind = kind, Text = text, Evidence = ["Kim: let's keep it in the session."], Meeting = "Weekly  sync", Date = new DateTimeOffset(2026, 12, 3, 15, 0, 0, TimeSpan.Zero),
            How = how, Target = target, Title = title,
        };

    [Test]
    public async Task ItsOffers_AreItsWaysToFile_WithTheirFlags()
    {
        var server = new FakeServer();
        using var source = await SignedIn(server).ConfigureAwait(false);

        var actions = await source.Offers(WorkKinds.Action, CancellationToken.None).ConfigureAwait(false);
        var decisions = await source.Offers(WorkKinds.Decision, CancellationToken.None).ConfigureAwait(false);

        Assert.That(actions, Is.EqualTo(new[] { new FilingOption("new-item", "New item", OnRef: false, Titled: true, Quotes: true, MaxLength: 8000) }));
        Assert.That(decisions, Is.EqualTo(new[] { new FilingOption("note-on-item", "Decision on the issue", OnRef: true, Titled: false, Quotes: false, MaxLength: 400) }));
        Assert.That(server.Asked.Count(a => a.Path.EndsWith("/filing", StringComparison.Ordinal)), Is.EqualTo(1), "read once for both kinds");
    }

    [Test]
    public async Task AnAction_IsFiledInARepository_WithItsTitleAndTheLinesQuoted()
    {
        var server = new FakeServer();
        using var source = await SignedIn(server).ConfigureAwait(false);

        var filed = await source.File(Work(WorkKinds.Action, "new-item", new FilingTarget { Repository = new KnownRepository("acme", "Widgets") }, title: "Zip code"), CancellationToken.None).ConfigureAwait(false);

        var body = server.Asked[^1].Body ?? throw new AssertionException("no body");
        Assert.That((body["how"]?.GetValue<string>(), body["kind"]?.GetValue<string>(), body["ref"], body["repository"]?.GetValue<string>(), body["title"]?.GetValue<string>()),
            Is.EqualTo(("new-item", "action", (JsonNode?)null, "acme/Widgets", "Zip code")));
        Assert.That(body["text"]?.GetValue<string>(), Does.StartWith("Action item: Keep the zip code in the session").And.Contain("> Kim: let's keep it in the session."));
        Assert.That((body["meeting"]?.GetValue<string>(), body["date"]?.GetValue<string>()), Is.EqualTo(("Weekly sync", "2026-12-03")));
        Assert.That(server.Asked[^1].Bearer, Is.EqualTo("access-1"), "as you");
        Assert.That((filed.Url, filed.Title, filed.Source, filed.How, filed.Target), Is.EqualTo(("https://tracker.example.org/items/41", "Zip code", "server:tracker.example.org", "new-item", "acme/Widgets")));
    }

    [Test]
    public async Task ADecision_OnAnIssue_IsTheItemAlone_WithinItsLength()
    {
        var server = new FakeServer();
        using var source = await SignedIn(server).ConfigureAwait(false);

        await source.File(Work(WorkKinds.Decision, "note-on-item", new FilingTarget { Ref = Issue }, new string('z', 600)), CancellationToken.None).ConfigureAwait(false);

        var body = server.Asked[^1].Body ?? throw new AssertionException("no body");
        Assert.That((body["ref"]?.GetValue<string>(), body["repository"], body["title"]), Is.EqualTo(("acme/Widgets#230", (JsonNode?)null, (JsonNode?)null)));
        var text = body["text"]?.GetValue<string>() ?? "";
        Assert.That(text, Does.StartWith("Decided: zzz").And.Not.Contain("Kim").And.Not.Contain("From the meeting"), "no quotes: the item alone, the meeting beside it");
        Assert.That(text, Has.Length.EqualTo(400));
        await Assert.ThrowsAsync<InvalidOperationException>(() => source.File(Work(WorkKinds.Decision, "nothing-like-it", new FilingTarget { Ref = Issue }), CancellationToken.None)).ConfigureAwait(false);
    }

    // -- Keep local ----------------------------------------------------------------------------------------------------

    [Test]
    public async Task AKeepLocalProjectsMeeting_IsNeverSentToIt()
    {
        var server = new FakeServer { Features = ["questions", "filing"] };
        using var source = await SignedIn(server).ConfigureAwait(false);
        var host = new LiveHost(source: source);
        await using (host.ConfigureAwait(false))
        {
            var project = await host.CreateProject("Private").ConfigureAwait(false);
            await host.Do("setKeepLocal", $"{{ key: \"{project}\", keepLocal: true }}", LiveHost.UserKey).ConfigureAwait(false);
            var (id, session) = await host.Record().ConfigureAwait(false);
            await host.Set(id, new { projectKey = project }).ConfigureAwait(false);
            lock (server.Asked)
                server.Asked.Clear();

            LiveHost.Say(session, 0, ("Kim", "Let's look at acme/Widgets#230 before we decide."));
            await host.Services.GetRequiredService<LiveContext>().Tick(CancellationToken.None).ConfigureAwait(false);
            var item = session.Agenda.Add(new AgendaEntry { Id = "", Kind = AgendaKinds.Decision, Text = "We keep it in the session", Status = AgendaKinds.Found, Probability = 1 });
            using var client = host.Client();
            var statuses = new List<int>();
            foreach (var (path, body) in new (string, object)[]
            {
                ($"/live/{id}/context", new { @ref = "acme/Widgets#230" }),
                ($"/live/{id}/agenda/{item}/filing", new { }),
                ($"/live/{id}/agenda/{item}/file", new { source = source.Key, how = "note-on-item", target = "acme/Widgets#230" }),
            })
            {
                using var response = await client.PostAsJsonAsync(path, body).ConfigureAwait(false);
                statuses.Add((int)response.StatusCode);
            }

            Assert.That(statuses, Is.EqualTo(new[] { 200, 409, 409 }), "a card by hand is put up without a look-up; filing is refused");
            Assert.That(session.Agenda.Following(AgendaKinds.Context, _ => true).Select(e => e.Status), Is.All.EqualTo(AgendaKinds.Local), "spotted or added, only their past shows");
            lock (server.Asked)
                Assert.That(server.Asked.Select(a => a.Path).Where(p => !string.Equals(p, "/ollo/v1/repositories", StringComparison.Ordinal)), Is.Empty,
                    "nothing about the meeting: no reference, no filing (the repositories it knows are read for every meeting)");
        }
    }

    // -- Helpers -------------------------------------------------------------------------------------------------------

    private ContextServer Source(FakeServer server)
    {
        server.Clock = _clock;
        return new ContextServer(new ContextServerOptions { Url = "https://tracker.example.org" }, _data, _clock, NullLogger.Instance, server);
    }

    internal async Task<ContextServer> SignedIn(FakeServer server)
    {
        var source = Source(server);
        await source.State(CancellationToken.None).ConfigureAwait(false);
        await source.StartSignIn(CancellationToken.None).ConfigureAwait(false);
        await Until(() => source.Configured).ConfigureAwait(false);
        return source;
    }

    /// <summary>Moves the clock a second at a time, giving the sign-in's polling a moment between, until <paramref name="done"/>.</summary>
    private async Task Until(Func<bool> done, Action? check = null)
    {
        for (var i = 0; i < 300 && !done(); i++)
        {
            check?.Invoke();
            _clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(15).ConfigureAwait(false);
        }
        check?.Invoke();
        Assert.That(done(), Is.True);
    }

    /// <summary>A context server that speaks the protocol, keeps what it was asked, and refuses as told.</summary>
    internal sealed class FakeServer : HttpMessageHandler
    {
        public const string OneThing = """
            { "id": "q-1", "asker": "design review", "text": "Where should the zip code live?",
              "options": [ { "label": "Session", "description": "Lost when the tab closes", "recommended": true }, { "label": "Cookie", "description": null, "recommended": false } ],
              "parts": [] }
            """;

        public const string Parts = """
            { "id": "q-2", "asker": "design review", "text": null, "options": [],
              "parts": [
                { "text": "Where should it live?", "header": "Storage", "multiSelect": false, "options": [ { "label": "Session", "recommended": true }, { "label": "Cookie" } ] },
                { "text": "Which pages need it?", "multiSelect": true, "options": [ { "label": "Sign-up" }, { "label": "Profile" } ] } ] }
            """;

        private const string Brief = """
            { "items": [
                { "kind": "review", "owner": "acme", "repo": "Widgets", "number": 238, "title": "Review the zip code fix", "why": "kim asked you", "url": "https://tracker.example.org/238", "at": "2026-12-02T09:00:00Z" },
                { "kind": "standup", "owner": "acme", "repo": "Gadgets", "number": null, "title": "Plan the next release", "why": "a kind Ollo doesn't have", "url": null, "at": "2026-12-01T09:00:00Z" },
                { "kind": "review", "owner": "elsewhere", "repo": "Thing", "number": 5, "title": "Not asked for", "why": "x", "url": null, "at": null } ],
              "errors": [] }
            """;

        private const string Offers = """
            { "offers": [
                { "kind": "action", "how": "new-item", "name": "New item", "target": "repository", "titled": true, "quotes": true, "maxLength": 8000 },
                { "kind": "decision", "how": "note-on-item", "name": "Decision on the issue", "target": "ref", "titled": false, "quotes": false, "maxLength": 400 } ] }
            """;

        private int _tokens;
        private int _refreshes;

        public List<(string Method, string Path, string? Bearer, JsonNode? Body, DateTimeOffset At)> Asked { get; } = [];

        /// <summary>What the device grant's polls answer, in turn, before it is allowed.</summary>
        public Queue<string> Polls { get; } = new();

        public string[] Features { get; init; } = ["questions", "filing", "brief"];

        public string Question { get; init; } = OneThing;

        public HashSet<string> Refused { get; } = new(StringComparer.Ordinal);

        public bool RefuseAll { get; set; }

        public bool RefreshRefused { get; set; }

        public bool RevokeFails { get; init; }

        public bool StaleAnswers { get; init; }

        public TimeProvider Clock { get; set; } = TimeProvider.System;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var text = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            var body = text.Length == 0 ? null : JsonNode.Parse(text);
            var path = request.RequestUri?.PathAndQuery ?? "";
            var bearer = request.Headers.Authorization?.Parameter;
            lock (Asked)
                Asked.Add((request.Method.Method, path, bearer, body, Clock.GetUtcNow()));
            var get = request.Method == HttpMethod.Get;
            var grant = body?["grant_type"]?.GetValue<string>();
            switch (path)
            {
                case "/ollo/v1" when get:
                    return Json(HttpStatusCode.OK, new JsonObject { ["name"] = "Tracker", ["version"] = 1, ["features"] = new JsonArray([.. Features.Select(f => (JsonNode?)f)]) }.ToJsonString());
                case "/ollo/v1/device":
                    return Json(HttpStatusCode.OK, """
                        { "device_code": "device-1", "user_code": "ABCD-1234", "verification_uri": "https://tracker.example.org/device",
                          "verification_uri_complete": "https://tracker.example.org/device?code=ABCD-1234", "expires_in": 600, "interval": 5 }
                        """);
                case "/ollo/v1/token" when grant is "refresh_token":
                    if (RefreshRefused)
                        return Json(HttpStatusCode.BadRequest, """{ "error": "invalid_grant", "message": "That sign-in was revoked." }""");
                    return Tokens(string.Create(CultureInfo.InvariantCulture, $"refresh-{++_refreshes + 1}"));
                case "/ollo/v1/token":
                    lock (Polls)
                        if (Polls.TryDequeue(out var error))
                            return Json(HttpStatusCode.BadRequest, $$"""{ "error": "{{error}}" }""");
                    return Tokens("refresh-1");
                case "/ollo/v1/revoke":
                    return RevokeFails ? Json(HttpStatusCode.InternalServerError, """{ "error": "oops" }""") : new HttpResponseMessage(HttpStatusCode.NoContent);
            }
            if (bearer is null || RefuseAll || Refused.Contains(bearer))
                return Json(HttpStatusCode.Unauthorized, """{ "error": "unauthorized", "message": "Sign in again." }""");
            return Sessions(path) ?? path switch
            {
                "/ollo/v1/me" => Json(HttpStatusCode.OK, """{ "login": "kim", "name": "Kim Lee" }"""),
                "/ollo/v1/repositories" => Json(HttpStatusCode.OK, """{ "repositories": [ { "owner": "acme", "repo": "Widgets", "spoken": ["widgets app"] }, { "owner": "acme", "repo": "Gadgets" } ] }"""),
                "/ollo/v1/items/acme/Widgets/230" => Json(HttpStatusCode.OK, $$"""
                    { "kind": "issue", "title": "Keep the zip code between steps", "state": "Review", "url": "https://tracker.example.org/230",
                      "notes": [ { "label": "Decided", "text": "Keep it in the session", "url": null }, { "label": "Linked", "text": "acme/Widgets#238", "url": "https://tracker.example.org/238" } ],
                      "question": {{Question}} }
                    """),
                "/ollo/v1/answers" when StaleAnswers => Json(HttpStatusCode.Conflict, """{ "error": "stale" }"""),
                "/ollo/v1/answers" => new HttpResponseMessage(HttpStatusCode.NoContent),
                "/ollo/v1/filing" when get => Json(HttpStatusCode.OK, Offers),
                "/ollo/v1/filing" => Json(HttpStatusCode.OK, """{ "url": "https://tracker.example.org/items/41", "title": "Zip code" }"""),
                _ when path.StartsWith("/ollo/v1/brief", StringComparison.Ordinal) => Json(HttpStatusCode.OK, Brief),
                _ => Json(HttpStatusCode.NotFound, """{ "error": "not_found" }"""),
            };
        }

        /// <summary>Its live sessions' answers; null for any other path.</summary>
        private HttpResponseMessage? Sessions(string path) =>
            path switch
            {
                    "/ollo/v1/items/acme/Widgets/230/sessions" => Json(HttpStatusCode.OK, """
                        { "sessions": [
                            { "id": "s-7", "shape": "review", "name": "Review", "people": ["Kim"], "waitsOn": "1 open thread", "joinable": true },
                            { "id": "s-8", "shape": "brainstorm", "name": "Something new" },
                            { "shape": "spec", "name": "No id" } ] }
                        """),
                    "/ollo/v1/sessions/s-7" => Json(HttpStatusCode.OK, """
                        { "id": "s-7", "shape": "review", "name": "Review", "joinable": true, "targets": [
                            { "type": "thread", "id": "t-1", "title": "src/checkout.ts:42", "text": "Should this keep the zip code?", "state": "open" },
                            { "type": "poll", "id": "x", "title": "?" },
                            { "type": "question", "id": "q-1", "title": "Where should the zip code live?", "options": [ { "label": "Session", "recommended": true } ] } ] }
                        """),
                    "/ollo/v1/sessions/s-7/join" => Json(HttpStatusCode.OK, """{ "participant": "p-3" }"""),
                    "/ollo/v1/sessions/s-7/leave" => new HttpResponseMessage(HttpStatusCode.NoContent),
                    "/ollo/v1/sessions/s-7/contributions" when StaleAnswers => Json(HttpStatusCode.Conflict, """{ "error": "stale" }"""),
                    "/ollo/v1/sessions/s-7/contributions" => Json(HttpStatusCode.OK, """{ "id": "c-9", "url": "https://tracker.example.org/sessions/7#c-9" }"""),
                    _ => null,
            };

        private HttpResponseMessage Tokens(string refresh) =>
            Json(HttpStatusCode.OK, string.Create(CultureInfo.InvariantCulture, $$"""{ "access_token": "access-{{++_tokens}}", "token_type": "Bearer", "expires_in": 3600, "refresh_token": "{{refresh}}" }"""));

        private static HttpResponseMessage Json(HttpStatusCode status, string json) =>
            new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }
}
