using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Ollo.Context.GitHub;

/// <summary>
/// GitHub as a context source: an issue's or a pull request's title, state, people, review, checks and links, in one
/// GraphQL request with your token (<see cref="GitHubContextOptions.Token"/>), to the API's host only. It knows the
/// repositories of <see cref="GitHubContextOptions.Owners"/>, or else every one your token's person works on. Its brief
/// (<see cref="Brief"/>) is what waits on that person, in one more request. It also files a meeting's work as you
/// (<see cref="IFilesWork"/>): an action item as a new issue, or either kind as a comment on the issue or pull request
/// the meeting was about.
/// </summary>
public sealed partial class GitHubSource : IContextSource, IGivesBriefs, IFilesWork, IDisposable
{
    /// <summary>The most of each kind a brief reads (GitHub's search, the most recently updated first).</summary>
    public const int MostInBrief = 50;

    /// <summary>The most repositories read for names: 5 pages of 100, the most recently pushed first.</summary>
    public const int MostRepositories = 500;

    private const int MostAbout = 280;

    private readonly GitHubContextOptions _options;
    private readonly HttpClient? _http;
    private readonly string? _problem;
    private readonly Uri? _api;
    private string? _login;

    public GitHubSource(GitHubContextOptions options, HttpMessageHandler? handler = null)
    {
        _options = options;
        if (string.IsNullOrWhiteSpace(options.Token))
            return;
        _problem = ContextConnections.Problem(options.ApiUrl, out _api);
        if (_api is null)
            return;
        _http = new HttpClient(handler ?? ContextConnections.For(_api).Handler(), disposeHandler: true) { Timeout = TimeSpan.FromSeconds(15) };
        _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Ollo", "1"));
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", options.Token.Trim());
    }

    public string Key => "github";

    public string Name => "GitHub";

    public bool Configured => _http is not null;

    public async Task<ContextSourceState> State(CancellationToken ct)
    {
        var state = new ContextSourceState { Key = Key, Name = Name, Configured = Configured, Where = _api?.Authority, Problem = _problem };
        if (!Configured)
            return state with { Problem = _problem ?? "No GitHub token: give Ollo one in Settings (such as the command gh auth token)." };
        try
        {
            _login ??= (await Send("query { viewer { login } }", new { }, ct).ConfigureAwait(false))["viewer"]?["login"]?.GetValue<string>();
            return state with { SignedInAs = _login };
        }
        catch (GitHubRefusedException e)
        {
            return state with { Problem = e.Message };
        }
        catch (HttpRequestException e)
        {
            return state with { Problem = $"GitHub didn't answer: {e.Message}" };
        }
    }

    public async Task<IReadOnlyList<KnownRepository>> Repositories(CancellationToken ct)
    {
        if (!Configured)
            return [];
        var owners = Owners();
        var found = new List<KnownRepository>();
        if (owners.Count == 0)
            await Page(RepositoriesOfViewer, after => new { after }, d => d["viewer"]?["repositories"], found, ct).ConfigureAwait(false);
        foreach (var owner in owners)
            await Page(RepositoriesOfOwner, after => new { owner, after }, d => d["repositoryOwner"]?["repositories"], found, ct).ConfigureAwait(false);
        return found.DistinctBy(r => r.Repository, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private List<string> Owners() => _options.Owners.Split(';', ',', ' ').Select(o => o.Trim()).Where(o => o.Length > 0).ToList();

    /// <summary>
    /// What waits on you: pull requests asking for your review, your own with changes asked for or checks failing, and
    /// open issues assigned to you. One request (three searches); only <see cref="GitHubContextOptions.Owners"/>' repositories
    /// when set, and only the asked ones when <paramref name="ask"/> names any (both picked out here, so a repository the
    /// token can't search doesn't fail the rest).
    /// </summary>
    public async Task<IReadOnlyList<BriefItem>> Brief(BriefAsk ask, CancellationToken ct)
    {
        if (!Configured)
            return [];
        var data = await Send(Waiting, new
        {
            reviews = "is:open is:pr archived:false review-requested:@me sort:updated-desc",
            mine = "is:open is:pr archived:false author:@me sort:updated-desc",
            assigned = "is:open is:issue archived:false assignee:@me sort:updated-desc",
            most = MostInBrief,
        }, ct).ConfigureAwait(false);
        return BriefOf(data, ask);
    }

    /// <summary>The brief's items from the searches' answer, for the owners and repositories asked.</summary>
    internal IReadOnlyList<BriefItem> BriefOf(JsonObject data, BriefAsk ask)
    {
        var owners = Owners();
        var items = new List<BriefItem>();
        void Add(JsonObject n, string kind, string why)
        {
            var repository = n["repository"]?["nameWithOwner"]?.GetValue<string>();
            if (repository?.Split('/') is not [var owner, var repo] || n["number"]?.GetValue<int>() is not { } number || !ask.Wants(repository))
                return;
            if (owners.Count > 0 && !owners.Contains(owner, StringComparer.OrdinalIgnoreCase))
                return;
            items.Add(new BriefItem
            {
                Source = Key, SourceName = Name, Kind = kind, Ref = new ContextRef(owner, repo, number), Title = n["title"]?.GetValue<string>() ?? "", Why = why,
                Url = n["url"]?.GetValue<string>(), At = n["updatedAt"]?.GetValue<DateTimeOffset>(),
            });
        }
        foreach (var pr in Nodes(data["reviews"]))
            Add(pr, BriefKinds.Review, Login(pr["author"]) is { } author ? $"{author} asked for your review" : "your review is asked for");
        foreach (var pr in Nodes(data["mine"]))
        {
            var changes = pr["reviewDecision"]?.GetValue<string>() is "CHANGES_REQUESTED";
            var failing = Checks(pr["commits"]?["nodes"]?[0]?["commit"]?["statusCheckRollup"]?["state"]?.GetValue<string>()) is "failing";
            if (changes)
                Add(pr, BriefKinds.Changes, failing ? "changes asked for, and checks failing" : "changes asked for");
            else if (failing)
                Add(pr, BriefKinds.Failing, "checks failing");
        }
        foreach (var issue in Nodes(data["assigned"]))
            Add(issue, BriefKinds.Assigned, "assigned to you");
        return items;
    }

    private async Task Page(string query, Func<string?, object> variables, Func<JsonObject, JsonNode?> list, List<KnownRepository> into, CancellationToken ct)
    {
        string? after = null;
        for (var page = 0; page < MostRepositories / 100; page++)
        {
            var repos = list(await Send(query, variables(after), ct).ConfigureAwait(false));
            foreach (var node in repos?["nodes"]?.AsArray() ?? [])
                if (node?["isArchived"]?.GetValue<bool>() != true && node?["nameWithOwner"]?.GetValue<string>()?.Split('/') is [var o, var r])
                    into.Add(new KnownRepository(o, r));
            if (repos?["pageInfo"]?["hasNextPage"]?.GetValue<bool>() != true)
                return;
            after = repos["pageInfo"]?["endCursor"]?.GetValue<string>();
        }
    }

    public async Task<ContextFacet> Look(ContextRef target, CancellationToken ct)
    {
        if (!Configured)
            return ContextFacet.Missing(this, ContextProblems.SignIn);
        try
        {
            var data = await Send(Card, new { owner = target.Owner, repo = target.Repo, number = target.Number }, ct).ConfigureAwait(false);
            return data["repository"]?["issueOrPullRequest"] is JsonObject found ? Facet(found) : ContextFacet.Missing(this, ContextProblems.NotFound);
        }
        catch (GitHubRefusedException e) when (e.Status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            return ContextFacet.Missing(this, ContextProblems.SignIn);
        }
        catch (GitHubRefusedException e) when (e.NotFound)
        {
            return ContextFacet.Missing(this, ContextProblems.NotFound);
        }
    }

    /// <summary>One issue or pull request as the card shows it.</summary>
    internal ContextFacet Facet(JsonObject n)
    {
        var pr = n["__typename"]?.GetValue<string>() is "PullRequest";
        var notes = new List<ContextNote>();
        void Add(string label, string? text, string? url = null)
        {
            if (!string.IsNullOrWhiteSpace(text))
                notes.Add(new ContextNote(label, text, url));
        }
        var state = n["state"]?.GetValue<string>();
        if (pr)
        {
            if (n["isDraft"]?.GetValue<bool>() == true && state is "OPEN")
                state = "DRAFT";
            Add("Author", Login(n["author"]));
            Add("Review", Review(n));
            Add("Checks", Checks(n["commits"]?["nodes"]?[0]?["commit"]?["statusCheckRollup"]?["state"]?.GetValue<string>()));
            Add("Changes", Changes(n));
            foreach (var issue in Nodes(n["closingIssuesReferences"]))
                Add("Closes", Linked(issue), issue["url"]?.GetValue<string>());
        }
        else
        {
            Add("Opened by", Login(n["author"]));
            Add("Assigned", string.Join(", ", Nodes(n["assignees"]).Select(Login).OfType<string>()));
            foreach (var fix in Nodes(n["closedByPullRequestsReferences"]))
                Add("Pull request", Linked(fix), fix["url"]?.GetValue<string>());
            if (n["comments"]?["totalCount"]?.GetValue<int>() is > 0 and var comments)
                Add("Comments", comments.ToString(CultureInfo.InvariantCulture));
        }
        Add("Labels", string.Join(", ", Nodes(n["labels"]).Select(l => l["name"]?.GetValue<string>()).OfType<string>()));
        if (n["updatedAt"]?.GetValue<DateTimeOffset>() is { } updated)
            Add("Updated", updated.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        Add("About", About(n["body"]?.GetValue<string>()));
        return new ContextFacet
        {
            Source = Key, SourceName = Name, Kind = pr ? "pullRequest" : "issue", Title = n["title"]?.GetValue<string>(), State = state,
            Url = n["url"]?.GetValue<string>(), Notes = notes,
        };
    }

    private static string? Review(JsonObject pr)
    {
        var decision = pr["reviewDecision"]?.GetValue<string>() switch
        {
            "APPROVED" => "approved",
            "CHANGES_REQUESTED" => "changes requested",
            "REVIEW_REQUIRED" => "review required",
            _ => null,
        };
        var waiting = Nodes(pr["reviewRequests"]).Select(r => r["requestedReviewer"]?["login"]?.GetValue<string>() ?? r["requestedReviewer"]?["name"]?.GetValue<string>()).OfType<string>().ToList();
        var reviewed = Nodes(pr["latestReviews"])
            .Select(r => (Login(r["author"]), r["state"]?.GetValue<string>()))
            .Where(r => r.Item1 is not null && r.Item2 is "APPROVED" or "CHANGES_REQUESTED")
            .Select(r => $"{r.Item1} {(r.Item2 is "APPROVED" ? "approved" : "asked for changes")}")
            .ToList();
        var parts = new List<string>();
        if (decision is not null)
            parts.Add(decision);
        parts.AddRange(reviewed);
        if (waiting.Count > 0)
            parts.Add("waiting on " + string.Join(", ", waiting));
        return parts.Count == 0 ? null : string.Join("; ", parts);
    }

    private static string? Checks(string? rollup) =>
        rollup switch
        {
            "SUCCESS" => "passing",
            "FAILURE" or "ERROR" => "failing",
            "PENDING" or "EXPECTED" => "running",
            _ => null,
        };

    private static string? Changes(JsonObject pr)
    {
        if (pr["changedFiles"]?.GetValue<int>() is not { } files)
            return null;
        var text = string.Create(CultureInfo.InvariantCulture, $"+{pr["additions"]?.GetValue<int>() ?? 0} −{pr["deletions"]?.GetValue<int>() ?? 0} in {files} file{(files == 1 ? "" : "s")}");
        return pr["headRefName"]?.GetValue<string>() is { } head ? $"{text}, {head} → {pr["baseRefName"]?.GetValue<string>()}" : text;
    }

    private static string Linked(JsonObject n) =>
        string.Create(CultureInfo.InvariantCulture, $"#{n["number"]?.GetValue<int>()} {n["title"]?.GetValue<string>()}{(n["state"]?.GetValue<string>() is { } s && s is not "OPEN" ? $" ({s.ToLowerInvariant()})" : "")}");

    /// <summary>The body's first paragraph of prose, without HTML comments, images or headings, cut short.</summary>
    internal static string? About(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
            return null;
        var text = HtmlComment.Replace(body, "");
        var paragraph = text.Split(["\r\n\r\n", "\n\n"], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault(p => !p.StartsWith('#') && !p.StartsWith("![", StringComparison.Ordinal) && !p.StartsWith('<') && !p.StartsWith("---", StringComparison.Ordinal));
        if (paragraph is null)
            return null;
        paragraph = Whitespace.Replace(paragraph, " ");
        return paragraph.Length > MostAbout ? paragraph[..MostAbout].TrimEnd() + "…" : paragraph;
    }

    // -- Filing a meeting's work ------------------------------------------------------------------------------------

    private static readonly FilingOption NewIssue = new("issue", "New issue", OnRef: false, Titled: true);
    private static readonly FilingOption CommentOn = new("comment", "Comment", OnRef: true, Titled: false);

    public Task<IReadOnlyList<FilingOption>> Offers(string kind, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<FilingOption>>(
            kind switch
            {
                WorkKinds.Action => [NewIssue, CommentOn],
                WorkKinds.Decision => [CommentOn],
                _ => [],
            }
        );

    /// <summary>The whole text, the lines quoted (<see cref="FilingText.Body(WorkToFile)"/>), as both options send it.</summary>
    public static string Body(WorkToFile work) => FilingText.Body(work);

    /// <summary>A new issue (<c>POST /repos/{owner}/{repo}/issues</c>) or a comment (<c>…/issues/{number}/comments</c>, for a pull request too).</summary>
    public async Task<FiledWork> File(WorkToFile work, CancellationToken ct)
    {
        var (path, payload, title) = work.How switch
        {
            "issue" when work.Target.Repository is { } repo => ($"repos/{Uri.EscapeDataString(repo.Owner)}/{Uri.EscapeDataString(repo.Repo)}/issues", (object)new { title = work.Title, body = Body(work) }, work.Title),
            "comment" when work.Target.Ref is { } on => (
                string.Create(CultureInfo.InvariantCulture, $"repos/{Uri.EscapeDataString(on.Owner)}/{Uri.EscapeDataString(on.Repo)}/issues/{on.Number}/comments"),
                (object)new { body = Body(work) },
                $"Comment on {on}"
            ),
            _ => throw new InvalidOperationException("GitHub doesn't take that."),
        };
        var answer = await Rest(path, payload, ct).ConfigureAwait(false);
        return new FiledWork
        {
            Url = answer["html_url"]?.GetValue<string>() ?? throw new InvalidOperationException("GitHub answered without a link."),
            Title = answer["title"]?.GetValue<string>() ?? title,
            Source = Key, SourceName = Name, How = work.How, Target = work.Target.ToString(),
        };
    }

    private async Task<JsonObject> Rest(string path, object payload, CancellationToken ct)
    {
        if (_http is null || _api is null)
            throw new InvalidOperationException("No GitHub token: give Ollo one in Settings.");
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(_api.AbsoluteUri.TrimEnd('/') + "/" + path)) { Content = JsonContent.Create(payload) };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        using var response = await _http.SendAsync(request, ct).ConfigureAwait(false);
        JsonObject body;
        try
        {
            body = await response.Content.ReadFromJsonAsync<JsonObject>(ct).ConfigureAwait(false) ?? [];
        }
        catch (JsonException)
        {
            body = [];
        }
        if (response.IsSuccessStatusCode)
            return body;
        var said = body["message"]?.GetValue<string>();
        throw new InvalidOperationException(response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => "GitHub refused the token: it may have expired or been revoked.",
            HttpStatusCode.Forbidden => "GitHub refused: the token may not write there, or the rate limit was reached.",
            HttpStatusCode.NotFound => "GitHub has no such repository or issue, or the token can't see it.",
            HttpStatusCode.Gone => "That repository has issues turned off.",
            var s => string.Create(CultureInfo.InvariantCulture, $"GitHub answered {(int)s}{(said is null ? "" : ": " + said)}."),
        });
    }

    private static string? Login(JsonNode? actor) => actor?["login"]?.GetValue<string>();

    private static IEnumerable<JsonObject> Nodes(JsonNode? connection) => (connection?["nodes"]?.AsArray() ?? []).OfType<JsonObject>();

    private async Task<JsonObject> Send(string query, object variables, CancellationToken ct)
    {
        if (_http is null || _api is null)
            throw new GitHubRefusedException(HttpStatusCode.Unauthorized, "No GitHub token.");
        using var response = await _http.PostAsJsonAsync(new Uri(_api.AbsoluteUri.TrimEnd('/') + "/graphql"), new { query, variables }, ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw new GitHubRefusedException(response.StatusCode, response.StatusCode switch
            {
                HttpStatusCode.Unauthorized => "GitHub refused the token: it may have expired or been revoked.",
                HttpStatusCode.Forbidden => "GitHub refused the request: the token may lack access, or the rate limit was reached.",
                var s => string.Create(CultureInfo.InvariantCulture, $"GitHub answered {(int)s}."),
            });
        var body = await response.Content.ReadFromJsonAsync<JsonObject>(ct).ConfigureAwait(false) ?? [];
        if (body["errors"] is JsonArray { Count: > 0 } errors && body["data"] is not JsonObject)
            throw new GitHubRefusedException(response.StatusCode, errors[0]?["message"]?.GetValue<string>() ?? "GitHub answered with an error.", errors.Any(e => e?["type"]?.GetValue<string>() is "NOT_FOUND"));
        if (body["errors"] is JsonArray { Count: > 0 } partial && partial.Any(e => e?["type"]?.GetValue<string>() is "NOT_FOUND"))
            throw new GitHubRefusedException(response.StatusCode, "Not found.", notFound: true);
        return body["data"] as JsonObject ?? [];
    }

    public void Dispose() => _http?.Dispose();

    private sealed class GitHubRefusedException(HttpStatusCode status, string message, bool notFound = false) : Exception(message)
    {
        public HttpStatusCode Status => status;

        public bool NotFound => notFound;
    }

    [GeneratedRegex("<!--.*?-->", RegexOptions.Singleline, matchTimeoutMilliseconds: 1000)]
    private static partial Regex HtmlComment { get; }

    [GeneratedRegex(@"\s+", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Whitespace { get; }

    // -- Queries ------------------------------------------------------------------------------------------------------

    private const string Fields = "nameWithOwner isArchived";

    private const string RepositoriesOfViewer = $$"""
        query($after: String) {
          viewer {
            repositories(first: 100, after: $after, affiliations: [OWNER, COLLABORATOR, ORGANIZATION_MEMBER], ownerAffiliations: [OWNER, COLLABORATOR, ORGANIZATION_MEMBER], orderBy: { field: PUSHED_AT, direction: DESC }) {
              nodes { {{Fields}} }
              pageInfo { hasNextPage endCursor }
            }
          }
        }
        """;

    private const string RepositoriesOfOwner = $$"""
        query($owner: String!, $after: String) {
          repositoryOwner(login: $owner) {
            repositories(first: 100, after: $after, orderBy: { field: PUSHED_AT, direction: DESC }) {
              nodes { {{Fields}} }
              pageInfo { hasNextPage endCursor }
            }
          }
        }
        """;

    private const string Waiting = """
        query($reviews: String!, $mine: String!, $assigned: String!, $most: Int!) {
          reviews: search(query: $reviews, type: ISSUE, first: $most) {
            nodes { ... on PullRequest { number title url updatedAt repository { nameWithOwner } author { login } } }
          }
          mine: search(query: $mine, type: ISSUE, first: $most) {
            nodes {
              ... on PullRequest {
                number title url updatedAt reviewDecision repository { nameWithOwner }
                commits(last: 1) { nodes { commit { statusCheckRollup { state } } } }
              }
            }
          }
          assigned: search(query: $assigned, type: ISSUE, first: $most) {
            nodes { ... on Issue { number title url updatedAt repository { nameWithOwner } } }
          }
        }
        """;

    private const string Card = """
        query($owner: String!, $repo: String!, $number: Int!) {
          repository(owner: $owner, name: $repo) {
            issueOrPullRequest(number: $number) {
              __typename
              ... on Issue {
                title state url updatedAt body
                author { login }
                assignees(first: 5) { nodes { login } }
                labels(first: 6) { nodes { name } }
                comments { totalCount }
                closedByPullRequestsReferences(first: 3, includeClosedPrs: true) { nodes { number title state url } }
              }
              ... on PullRequest {
                title state isDraft url updatedAt body
                author { login }
                labels(first: 6) { nodes { name } }
                reviewDecision additions deletions changedFiles baseRefName headRefName
                reviewRequests(first: 5) { nodes { requestedReviewer { ... on User { login } ... on Team { name } } } }
                latestReviews(first: 5) { nodes { author { login } state } }
                commits(last: 1) { nodes { commit { statusCheckRollup { state } } } }
                closingIssuesReferences(first: 3) { nodes { number title state url } }
              }
            }
          }
        }
        """;
}
