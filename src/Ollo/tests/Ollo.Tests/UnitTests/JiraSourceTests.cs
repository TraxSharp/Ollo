using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Ollo.Context;
using Ollo.Context.Jira;

namespace Ollo.Tests.UnitTests;

/// <summary>Jira as a context source: issue keys said or typed, what a card says, the brief, and filing; only to the site, with the token.</summary>
[TestFixture]
public class JiraSourceTests
{
    private static readonly ContextRef Issue = ContextRef.Jira("wid", 238);

    [TestCase("WID-238", "WID-238")]
    [TestCase("wid-238", "WID-238")]
    [TestCase("acme/Widgets#238", "acme/Widgets#238")]
    [TestCase("WID-0", null)]
    [TestCase("W-1", null)]
    [TestCase("acme/Widgets", null)]
    [TestCase("WID 238", null)]
    public void AReference_IsParsed_AsWrittenOrAsAJiraKey(string text, string? parsed) =>
        Assert.That(ContextRef.Parse(text)?.ToString(), Is.EqualTo(parsed));

    [TestCase("Did WID-238 land?")]
    [TestCase("did wid two thirty eight land")]
    [TestCase("the widgets ticket 238 one")]
    public void AJiraKey_IsSpotted_WithNoKindWord_AndItsProjectsName_WithOne(string said)
    {
        var names = new RepositoryNames([new KnownRepository(ContextRef.JiraOwner, "WID") { Spoken = ["Widgets", "w i d"] }], "");

        var found = ContextSpotter.Spot(said, names, focus: null).Found;

        Assert.That(found.Select(f => f.Ref.ToString()), Is.EqualTo(new[] { "WID-238" }));
    }

    [TestCase("we onboarded widgets three new merchants")]
    [TestCase("the widgets 238 one")]
    public void AProjectsNameAndANumber_AreNotAnIssue(string said)
    {
        var names = new RepositoryNames([new KnownRepository(ContextRef.JiraOwner, "WID") { Spoken = ["Widgets", "w i d"] }], "");

        Assert.That(ContextSpotter.Spot(said, names, focus: null).Found, Is.Empty);
    }

    [Test]
    public async Task ASiteNotOverHttps_IsRefused_AndNothingIsSent()
    {
        using var plain = new JiraSource(new JiraContextOptions { Url = "http://jira.local", Email = "kim@example.org", Token = "t" });

        Assert.That((plain.Configured, (await plain.State(CancellationToken.None)).Problem), Is.EqualTo((false, "Jira is reached only over https://, so the API token isn't sent in the clear.")));
    }

    [Test]
    public async Task ItsProjects_AreReadPageByPage_OnlyThoseAskedFor_SaidByKeyOrName()
    {
        var pages = new Queue<string>([
            """{ "values": [ { "key": "WID", "name": "Widgets" }, { "key": "SHOP", "name": "Shop" } ], "isLast": false }""",
            """{ "values": [ { "key": "OPS", "name": "Operations" } ], "isLast": true }""",
        ]);
        var uris = new List<string>();
        var handler = new Answering(request =>
        {
            uris.Add(request.RequestUri?.PathAndQuery ?? "");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(pages.Dequeue(), Encoding.UTF8, "application/json") });
        });
        using var source = new JiraSource(new JiraContextOptions { Url = "https://acme.atlassian.net", Email = "kim@example.org", Token = "t", Projects = "wid, ops" }, handler);

        var found = await source.Repositories(CancellationToken.None);

        Assert.That(uris, Is.EqualTo(new[] { "/rest/api/3/project/search?maxResults=50&startAt=0", "/rest/api/3/project/search?maxResults=50&startAt=50" }));
        Assert.That(found.Select(r => $"{r.Owner}/{r.Repo}: {string.Join(" | ", r.Spoken)}"), Is.EqualTo(new[] { "jira/WID: Widgets | w i d", "jira/OPS: Operations | o p s" }));
    }

    [Test]
    public void OnlyJiraKnowsAJiraIssue_AndJiraKnowsNothingElse()
    {
        using var jira = Source(HttpStatusCode.OK, "{}").Source;
        IContextSource github = new Ollo.Context.GitHub.GitHubSource(new GitHubContextOptions());

        Assert.That((jira.Knows(Issue), jira.Knows(new ContextRef("acme", "web", 1))), Is.EqualTo((true, false)));
        Assert.That((github.Knows(Issue), github.Knows(new ContextRef("acme", "web", 1))), Is.EqualTo((false, true)));
    }

    [Test]
    public async Task AnIssue_ShowsItsSummaryStatusTypeAssigneeSprintAndLinks()
    {
        var (source, uris, _) = Source(HttpStatusCode.OK, """
            { "key": "WID-238", "fields": {
              "summary": "Keep the zip code between steps", "status": { "name": "In Review" }, "issuetype": { "name": "Story" },
              "assignee": { "displayName": "Kim Lee" }, "priority": { "name": "High" },
              "customfield_10020": [ { "name": "Sprint 11" }, { "name": "Sprint 12" } ],
              "issuelinks": [ { "type": { "outward": "blocks", "inward": "is blocked by" }, "outwardIssue": { "key": "WID-240" } } ] } }
            """);

        var facet = await source.Look(Issue, CancellationToken.None);

        Assert.That(uris.Single(), Does.StartWith("https://acme.atlassian.net/rest/api/3/issue/WID-238?fields="));
        Assert.That((facet.Kind, facet.Title, facet.State, facet.Url), Is.EqualTo(("issue", "Keep the zip code between steps", "In Review", "https://acme.atlassian.net/browse/WID-238")));
        Assert.That(facet.Notes.Select(n => $"{n.Label}: {n.Text}"), Is.EqualTo(new[] { "Type: Story", "Assignee: Kim Lee", "Priority: High", "Sprint: Sprint 12", "Linked: blocks WID-240" }));
    }

    [TestCase(HttpStatusCode.NotFound, ContextProblems.NotFound)]
    [TestCase(HttpStatusCode.Unauthorized, ContextProblems.SignIn)]
    public async Task AnIssueItCantShow_SaysWhy(HttpStatusCode status, string problem)
    {
        var (source, _, _) = Source(status, """{ "errorMessages": ["Issue does not exist or you do not have permission to see it."] }""");

        Assert.That((await source.Look(Issue, CancellationToken.None)).Problem, Is.EqualTo(problem));
    }

    [Test]
    public async Task ItsBrief_IsTheOpenIssuesAssignedToYou_InTheProjectsAsked()
    {
        var (source, uris, _) = Source(HttpStatusCode.OK, """
            { "issues": [
              { "key": "WID-238", "fields": { "summary": "Keep the zip code", "updated": "2026-12-02T09:00:00.000+0000", "status": { "name": "In Progress" } } },
              { "key": "SHOP-9", "fields": { "summary": "Not asked for" } } ] }
            """);

        var brief = await source.Brief(new BriefAsk(["jira/WID"]), CancellationToken.None);

        Assert.That(Uri.UnescapeDataString(uris.Single()), Does.Contain("jql=assignee = currentUser() AND statusCategory != Done"));
        Assert.That(brief.Select(b => (b.Ref?.ToString(), b.Kind, b.Why)), Is.EqualTo(new[] { ((string?)"WID-238", BriefKinds.Assigned, "assigned to you (In Progress)") }));
    }

    [Test]
    public async Task AnAction_IsFiledAsATask_AndADecisionAsAComment_InAtlassiansDocumentFormat()
    {
        var (source, uris, asked) = Source(HttpStatusCode.Created, """{ "key": "WID-241", "id": "77" }""");
        var work = new WorkToFile { Kind = WorkKinds.Action, Text = "Send the notes", Meeting = "Weekly", Date = new DateTimeOffset(2026, 12, 3, 9, 0, 0, TimeSpan.Zero) };

        var task = await source.File(work with { How = "task", Title = "Send the notes", Target = FilingTarget.Parse("jira/WID") ?? new() }, CancellationToken.None);
        var comment = await source.File(work with { Kind = WorkKinds.Decision, How = "comment", Target = FilingTarget.Parse("WID-238") ?? new() }, CancellationToken.None);

        Assert.That(uris, Is.EqualTo(new[] { "https://acme.atlassian.net/rest/api/3/issue", "https://acme.atlassian.net/rest/api/3/issue/WID-238/comment" }));
        Assert.That(asked[0]?["fields"]?["project"]?["key"]?.GetValue<string>(), Is.EqualTo("WID"));
        Assert.That(asked[0]?["fields"]?["description"]?["type"]?.GetValue<string>(), Is.EqualTo("doc"));
        Assert.That(asked[1]?["body"]?["content"]?[0]?["content"]?[0]?["text"]?.GetValue<string>(), Is.Not.Empty);
        Assert.That((task.Url, comment.Url), Is.EqualTo(("https://acme.atlassian.net/browse/WID-241", "https://acme.atlassian.net/browse/WID-238?focusedCommentId=77")));
        await Assert.ThrowsAsync<InvalidOperationException>(() => source.File(work with { How = "comment", Target = FilingTarget.Parse("acme/web#3") ?? new() }, CancellationToken.None)).ConfigureAwait(false);
    }

    [Test]
    public void WithoutASiteEmailAndToken_ItIsOff()
    {
        using var off = new JiraSource(new JiraContextOptions { Url = "https://acme.atlassian.net", Token = "t" });

        Assert.That(off.Configured, Is.False);
    }

    private static (JiraSource Source, List<string> Uris, List<JsonObject?> Asked) Source(HttpStatusCode status, string answer)
    {
        var uris = new List<string>();
        var asked = new List<JsonObject?>();
        var handler = new Answering(async request =>
        {
            Assert.That(request.Headers.Authorization?.Scheme, Is.EqualTo("Basic"));
            uris.Add(request.RequestUri?.AbsoluteUri ?? "");
            asked.Add(request.Content is null ? null : JsonNode.Parse(await request.Content.ReadAsStringAsync().ConfigureAwait(false))?.AsObject());
            return new HttpResponseMessage(status) { Content = new StringContent(answer, Encoding.UTF8, "application/json") };
        });
        return (new JiraSource(new JiraContextOptions { Url = "https://acme.atlassian.net", Email = "kim@example.org", Token = "t" }, handler), uris, asked);
    }

    private sealed class Answering(Func<HttpRequestMessage, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => answer(request);
    }
}
