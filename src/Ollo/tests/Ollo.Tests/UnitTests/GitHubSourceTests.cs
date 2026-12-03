using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Ollo.Context;
using Ollo.Context.GitHub;

namespace Ollo.Tests.UnitTests;

/// <summary>GitHub as a context source: what a card says of a pull request and an issue, and what it says when it can't.</summary>
[TestFixture]
public class GitHubSourceTests
{
    private static readonly ContextRef Pr = new("acme", "WidgetShop", 238);

    [Test]
    public async Task APullRequest_ShowsItsReviewChecksAndWhatItCloses()
    {
        var (source, asked) = Source(HttpStatusCode.OK, """
            { "data": { "repository": { "issueOrPullRequest": {
              "__typename": "PullRequest", "title": "Fix the sign-up form", "state": "OPEN", "isDraft": true,
              "url": "https://github.com/acme/WidgetShop/pull/238", "updatedAt": "2026-12-01T10:00:00Z",
              "body": "<!-- template -->\n## Why\n\nThe form lost the zip code when the page reloaded.\n\nMore.",
              "author": { "login": "sam" }, "labels": { "nodes": [ { "name": "bug" } ] },
              "reviewDecision": "REVIEW_REQUIRED", "additions": 40, "deletions": 3, "changedFiles": 2,
              "baseRefName": "main", "headRefName": "fix/zip",
              "reviewRequests": { "nodes": [ { "requestedReviewer": { "login": "lee" } } ] },
              "latestReviews": { "nodes": [] },
              "commits": { "nodes": [ { "commit": { "statusCheckRollup": { "state": "FAILURE" } } } ] },
              "closingIssuesReferences": { "nodes": [ { "number": 230, "title": "Zip code lost", "state": "OPEN", "url": "https://github.com/x/230" } ] }
            } } } }
            """);

        var facet = await source.Look(Pr, CancellationToken.None);

        Assert.That(facet.Problem, Is.Null);
        Assert.That((facet.Kind, facet.State, facet.Title), Is.EqualTo(("pullRequest", "DRAFT", "Fix the sign-up form")));
        var notes = facet.Notes.ToDictionary(n => n.Label, n => n.Text, StringComparer.Ordinal);
        Assert.That(notes["Review"], Is.EqualTo("review required; waiting on lee"));
        Assert.That(notes["Checks"], Is.EqualTo("failing"));
        Assert.That(notes["Changes"], Is.EqualTo("+40 −3 in 2 files, fix/zip → main"));
        Assert.That(notes["Closes"], Is.EqualTo("#230 Zip code lost"));
        Assert.That(notes["About"], Is.EqualTo("The form lost the zip code when the page reloaded."));
        Assert.That(asked[0]?["variables"]?["number"]?.GetValue<int>(), Is.EqualTo(238), "only the reference goes out");
        Assert.That(asked[0]?["variables"]?.AsObject().Select(p => p.Key), Is.EquivalentTo(new[] { "owner", "repo", "number" }));
    }

    [Test]
    public async Task AnIssue_ShowsWhoOpenedItAndThePullRequestsForIt()
    {
        var (source, _) = Source(HttpStatusCode.OK, """
            { "data": { "repository": { "issueOrPullRequest": {
              "__typename": "Issue", "title": "Zip code lost", "state": "OPEN", "url": "https://github.com/x/230",
              "author": { "login": "kim" }, "assignees": { "nodes": [ { "login": "sam" } ] }, "labels": { "nodes": [] },
              "comments": { "totalCount": 4 },
              "closedByPullRequestsReferences": { "nodes": [ { "number": 238, "title": "Fix the sign-up form", "state": "MERGED", "url": "https://github.com/x/238" } ] }
            } } } }
            """);

        var facet = await source.Look(Pr with { Number = 230 }, CancellationToken.None);

        var notes = facet.Notes.ToDictionary(n => n.Label, n => n.Text, StringComparer.Ordinal);
        Assert.That(facet.Kind, Is.EqualTo("issue"));
        Assert.That(notes["Opened by"], Is.EqualTo("kim"));
        Assert.That(notes["Assigned"], Is.EqualTo("sam"));
        Assert.That(notes["Pull request"], Is.EqualTo("#238 Fix the sign-up form (merged)"));
        Assert.That(notes["Comments"], Is.EqualTo("4"));
    }

    [Test]
    public async Task NoSuchOne_IsNotFound()
    {
        var (source, _) = Source(HttpStatusCode.OK, """
            { "data": { "repository": null }, "errors": [ { "type": "NOT_FOUND", "message": "Could not resolve to a Repository" } ] }
            """);

        Assert.That((await source.Look(Pr, CancellationToken.None)).Problem, Is.EqualTo(ContextProblems.NotFound));
    }

    [Test]
    public async Task ARefusedToken_AsksToSignIn()
    {
        var (source, _) = Source(HttpStatusCode.Unauthorized, """{ "message": "Bad credentials" }""");

        Assert.That((await source.Look(Pr, CancellationToken.None)).Problem, Is.EqualTo(ContextProblems.SignIn));
        Assert.That((await source.State(CancellationToken.None)).Problem, Does.Contain("refused the token"));
    }

    [Test]
    public void WithoutAToken_ItIsNotSetUp() => Assert.That(new GitHubSource(new GitHubContextOptions()).Configured, Is.False);

    [TestCase("https://api.github.com", true)]
    [TestCase("http://localhost:5410", true)]
    [TestCase("http://192.168.1.20:5410", true)]
    [TestCase("http://tracker.example.org", false)]
    [TestCase("ftp://example.com", false)]
    public void AnAddress_IsHttps_OrPlainHttpOnYourOwnNetwork(string url, bool allowed) =>
        Assert.That(ContextConnections.Problem(url, out _), allowed ? Is.Null : Is.Not.Null);

    [Test]
    public void AConnection_GoesOnlyToTheSourcesHost()
    {
        var connections = ContextConnections.For(new Uri("https://api.github.com"));

        Assert.That(connections.Refusal(new Uri("https://api.github.com/graphql")), Is.Null);
        Assert.That(connections.Refusal(new Uri("https://evil.example.com/graphql")), Is.Not.Null);
        Assert.That(connections.Refusal(new Uri("https://api.github.com:8443/graphql")), Is.Not.Null);
    }

    private static WorkToFile Work(string kind, string how, FilingTarget target, string title = "") =>
        new()
        {
            Kind = kind, Text = "Send the notes", Owner = "Dana", Evidence = ["Dana: I'll send the notes tonight."], Meeting = "Weekly sync",
            Date = new DateTimeOffset(2026, 12, 3, 15, 0, 0, TimeSpan.Zero), How = how, Target = target, Title = title,
        };

    [Test]
    public async Task AnAction_IsANewIssueOrAComment_ADecisionOnlyAComment()
    {
        var github = new GitHubSource(new GitHubContextOptions { Token = "t" });

        Assert.That((await github.Offers(WorkKinds.Action, CancellationToken.None).ConfigureAwait(false)).Select(o => (o.How, o.OnRef, o.Titled, o.Quotes)),
            Is.EqualTo(new[] { ("issue", false, true, true), ("comment", true, false, true) }));
        Assert.That((await github.Offers(WorkKinds.Decision, CancellationToken.None).ConfigureAwait(false)).Select(o => o.How), Is.EqualTo(new[] { "comment" }));
        Assert.That(await github.Offers("question", CancellationToken.None).ConfigureAwait(false), Is.Empty);
    }

    [Test]
    public async Task AnActionFiledAsAnIssue_IsPostedToTheRepository_WithItsTitleAndText()
    {
        var (source, asked, uris) = Filing(HttpStatusCode.Created, """{ "html_url": "https://github.com/acme/web/issues/41", "title": "Send the notes" }""");

        var filed = await source.File(Work(WorkKinds.Action, "issue", new FilingTarget { Repository = new KnownRepository("acme", "web") }, "Send the notes"), CancellationToken.None);

        Assert.That(uris.Single(), Is.EqualTo("https://api.github.com/repos/acme/web/issues"));
        Assert.That(asked[0]?["title"]?.GetValue<string>(), Is.EqualTo("Send the notes"));
        Assert.That(asked[0]?["body"]?.GetValue<string>(), Does.Contain("From the meeting “Weekly sync” on 2026-12-03").And.Contain("> Dana: I'll send the notes tonight."));
        Assert.That((filed.Url, filed.Title, filed.Source, filed.How, filed.Target), Is.EqualTo(("https://github.com/acme/web/issues/41", "Send the notes", "github", "issue", "acme/web")));
    }

    [Test]
    public async Task ADecision_IsACommentOnTheIssueOrPullRequest()
    {
        var (source, asked, uris) = Filing(HttpStatusCode.Created, """{ "html_url": "https://github.com/acme/web/pull/238#issuecomment-1" }""");

        var filed = await source.File(Work(WorkKinds.Decision, "comment", new FilingTarget { Ref = new ContextRef("acme", "web", 238) }), CancellationToken.None);

        Assert.That(uris.Single(), Is.EqualTo("https://api.github.com/repos/acme/web/issues/238/comments"));
        Assert.That(asked[0]?.Select(p => p.Key), Is.EqualTo(new[] { "body" }), "a comment has no title");
        Assert.That(asked[0]?["body"]?.GetValue<string>(), Does.StartWith("Decided: Send the notes"));
        Assert.That(filed.Title, Is.EqualTo("Comment on acme/web#238"));
    }

    [Test]
    public async Task ARefusal_SaysWhy()
    {
        var (source, _, _) = Filing(HttpStatusCode.Forbidden, """{ "message": "Resource not accessible by integration" }""");

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            source.File(Work(WorkKinds.Action, "issue", new FilingTarget { Repository = new KnownRepository("acme", "web") }, "T"), CancellationToken.None)).ConfigureAwait(false);

        Assert.That(refused?.Message, Does.Contain("may not write there"));
    }

    private static (GitHubSource Source, List<JsonObject?> Asked, List<string> Uris) Filing(HttpStatusCode status, string answer)
    {
        var asked = new List<JsonObject?>();
        var uris = new List<string>();
        var handler = new Answering(async request =>
        {
            uris.Add(request.RequestUri?.AbsoluteUri ?? "");
            asked.Add(request.Content is null ? null : JsonNode.Parse(await request.Content.ReadAsStringAsync().ConfigureAwait(false))?.AsObject());
            return new HttpResponseMessage(status) { Content = new StringContent(answer, Encoding.UTF8, "application/json") };
        });
        return (new GitHubSource(new GitHubContextOptions { Token = "t" }, handler), asked, uris);
    }

    private static (GitHubSource Source, List<JsonObject?> Asked) Source(HttpStatusCode status, string answer)
    {
        var asked = new List<JsonObject?>();
        var handler = new Answering(async request =>
        {
            asked.Add(request.Content is null ? null : JsonNode.Parse(await request.Content.ReadAsStringAsync().ConfigureAwait(false))?.AsObject());
            return new HttpResponseMessage(status) { Content = new StringContent(answer, Encoding.UTF8, "application/json") };
        });
        return (new GitHubSource(new GitHubContextOptions { Token = "t" }, handler), asked);
    }

    private sealed class Answering(Func<HttpRequestMessage, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => answer(request);
    }
}
