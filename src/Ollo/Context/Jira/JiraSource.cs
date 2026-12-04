using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Ollo.Context.Jira;

/// <summary>
/// Jira Cloud as a context source, with an API token (<see cref="JiraContextOptions"/>), to the site's host only. Its
/// "repositories" are its projects (<c>jira/WID</c>), so a meeting names an issue by its key ("WID-238", "wid two
/// thirty eight"). A card shows the issue's summary, status, type, assignee, priority, sprint and links; the brief is
/// the open issues assigned to you; an action item is filed as a new task in a project, either kind as a comment.
/// </summary>
public sealed class JiraSource : IContextSource, IGivesBriefs, IFilesWork, IDisposable
{
    public const int MostInBrief = 50;

    public const int MostProjects = 500;

    private const int MostLinks = 5;

    /// <summary>Jira Cloud's sprint field on most sites; a site that keeps it elsewhere shows no sprint.</summary>
    private const string SprintField = "customfield_10020";

    private readonly JiraContextOptions _options;
    private readonly HttpClient? _http;
    private readonly string? _problem;
    private readonly Uri? _site;
    private string? _me;

    public JiraSource(JiraContextOptions options, HttpMessageHandler? handler = null)
    {
        _options = options;
        if (string.IsNullOrWhiteSpace(options.Token) || string.IsNullOrWhiteSpace(options.Url) || string.IsNullOrWhiteSpace(options.Email))
            return;
        _problem = ContextConnections.Problem(options.Url, out _site);
        if (_site is not null && !string.Equals(_site.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal))
            (_problem, _site) = ("Jira is reached only over https://, so the API token isn't sent in the clear.", null);
        if (_site is null)
            return;
        _http = new HttpClient(handler ?? ContextConnections.For(_site).Handler(), disposeHandler: true) { Timeout = TimeSpan.FromSeconds(15) };
        _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Ollo", "1"));
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{options.Email.Trim()}:{options.Token.Trim()}"));
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", basic);
    }

    public string Key => "jira";

    public string Name => "Jira";

    public bool Configured => _http is not null;

    public bool Knows(ContextRef target) => target.IsJira;

    public void Dispose() => _http?.Dispose();

    public async Task<ContextSourceState> State(CancellationToken ct)
    {
        var state = new ContextSourceState { Key = Key, Name = Name, Configured = Configured, Where = _site?.Authority, Problem = _problem };
        if (!Configured)
            return state with { Problem = _problem ?? "No Jira site, email and API token: set them up in Settings." };
        try
        {
            _me ??= Text(await Get("/rest/api/3/myself", ct).ConfigureAwait(false), "displayName");
            return state with { SignedInAs = _me };
        }
        catch (Exception e) when (e is InvalidOperationException or HttpRequestException)
        {
            return state with { Problem = e.Message };
        }
    }

    /// <summary>Its projects, as <c>jira/KEY</c>, said as their key ("wid") or their name ("widgets"); only <see cref="JiraContextOptions.Projects"/> when set.</summary>
    public async Task<IReadOnlyList<KnownRepository>> Repositories(CancellationToken ct)
    {
        if (!Configured)
            return [];
        var only = Projects();
        var found = new List<KnownRepository>();
        for (var start = 0; start < MostProjects; start += 50)
        {
            var page = await Get(string.Create(CultureInfo.InvariantCulture, $"/rest/api/3/project/search?maxResults=50&startAt={start}"), ct).ConfigureAwait(false);
            foreach (var p in Objects(page["values"]))
                if (Text(p, "key") is { } key && (only.Count == 0 || only.Contains(key, StringComparer.OrdinalIgnoreCase)))
                    found.Add(new KnownRepository(ContextRef.JiraOwner, key.ToUpperInvariant()) { Spoken = Text(p, "name") is { } name ? [name, Spelled(key)] : [Spelled(key)] });
            if (page["isLast"] is JsonValue last && last.TryGetValue<bool>(out var done) && done)
                break;
        }
        return found;
    }

    public async Task<ContextFacet> Look(ContextRef target, CancellationToken ct)
    {
        if (!Configured)
            return ContextFacet.Missing(this, ContextProblems.SignIn);
        if (!target.IsJira)
            return ContextFacet.Missing(this, ContextProblems.NotFound);
        JsonObject issue;
        try
        {
            issue = await Get($"/rest/api/3/issue/{Uri.EscapeDataString(target.ToString())}?fields=summary,status,assignee,issuetype,priority,issuelinks,{SprintField}", ct).ConfigureAwait(false);
        }
        catch (JiraRefusedException e) when (e.Status is HttpStatusCode.NotFound)
        {
            return ContextFacet.Missing(this, ContextProblems.NotFound);
        }
        catch (JiraRefusedException e) when (e.Status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            return ContextFacet.Missing(this, ContextProblems.SignIn);
        }
        return Facet(target, issue);
    }

    internal ContextFacet Facet(ContextRef target, JsonObject issue)
    {
        var fields = issue["fields"] as JsonObject ?? [];
        var notes = new List<ContextNote>();
        void Note(string label, string? text)
        {
            if (!string.IsNullOrWhiteSpace(text))
                notes.Add(new ContextNote(label, FilingText.Cut(text, Servers.ContextServerJson.MostNote)));
        }
        Note("Type", Text(fields["issuetype"], "name"));
        Note("Assignee", Text(fields["assignee"], "displayName") ?? "unassigned");
        Note("Priority", Text(fields["priority"], "name"));
        Note("Sprint", Objects(fields[SprintField]).Select(s => Text(s, "name")).LastOrDefault(n => n is not null));
        foreach (var link in Objects(fields["issuelinks"]).Take(MostLinks))
        {
            var (how, other) = link["outwardIssue"] is JsonObject o ? (Text(link["type"], "outward"), Text(o, "key")) : (Text(link["type"], "inward"), Text(link["inwardIssue"], "key"));
            if (how is not null && other is not null)
                notes.Add(new ContextNote("Linked", $"{how} {other}", Browse(other)));
        }
        return new ContextFacet
        {
            Source = Key, SourceName = Name, Kind = "issue", Title = Text(fields, "summary"), State = Text(fields["status"], "name"),
            Url = Browse(target.ToString()), Notes = notes,
        };
    }

    /// <summary>The open issues assigned to you, the most recently updated first; only the projects asked, when any are.</summary>
    public async Task<IReadOnlyList<BriefItem>> Brief(BriefAsk ask, CancellationToken ct)
    {
        if (!Configured)
            return [];
        const string jql = "assignee = currentUser() AND statusCategory != Done ORDER BY updated DESC";
        var found = await Get(string.Create(CultureInfo.InvariantCulture, $"/rest/api/3/search/jql?jql={Uri.EscapeDataString(jql)}&fields=summary,updated,status&maxResults={MostInBrief}"), ct).ConfigureAwait(false);
        return BriefOf(found, ask);
    }

    internal IReadOnlyList<BriefItem> BriefOf(JsonObject found, BriefAsk ask)
    {
        var only = Projects();
        var items = new List<BriefItem>();
        foreach (var issue in Objects(found["issues"]))
        {
            if (ContextRef.Parse(Text(issue, "key")) is not { IsJira: true } target || !ask.Wants(target.Repository))
                continue;
            if (only.Count > 0 && !only.Contains(target.Repo, StringComparer.OrdinalIgnoreCase))
                continue;
            var fields = issue["fields"] as JsonObject ?? [];
            items.Add(new BriefItem
            {
                Source = Key, SourceName = Name, Kind = BriefKinds.Assigned, Ref = target, Title = Text(fields, "summary") ?? target.ToString(),
                Why = Text(fields["status"], "name") is { } status ? $"assigned to you ({status})" : "assigned to you", Url = Browse(target.ToString()),
                At = DateTimeOffset.TryParse(Text(fields, "updated"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var at) ? at : null,
            });
        }
        return items;
    }

    public Task<IReadOnlyList<FilingOption>> Offers(string kind, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<FilingOption>>(
            !Configured ? []
            : kind is WorkKinds.Action ? [new FilingOption("task", "New task", OnRef: false, Titled: true), new FilingOption("comment", "Comment", OnRef: true, Titled: false)]
            : [new FilingOption("comment", "Comment", OnRef: true, Titled: false)]);

    /// <summary>Files <paramref name="work"/> as you: a new task in a project, or a comment on an issue, with the text the page showed.</summary>
    public async Task<FiledWork> File(WorkToFile work, CancellationToken ct)
    {
        var body = Document(FilingText.Body(work));
        switch (work.How)
        {
            case "task" when work.Target.Repository is { Owner: ContextRef.JiraOwner } project:
            {
                var made = await Post("/rest/api/3/issue", new
                {
                    fields = new { project = new { key = project.Repo }, summary = work.Title, issuetype = new { name = "Task" }, description = body },
                }, ct).ConfigureAwait(false);
                var key = Text(made, "key") ?? throw new InvalidOperationException("Jira answered without the new issue's key.");
                return Filed(work, Browse(key), work.Title);
            }
            case "comment" when work.Target.Ref is { IsJira: true } on:
            {
                var made = await Post($"/rest/api/3/issue/{Uri.EscapeDataString(on.ToString())}/comment", new { body }, ct).ConfigureAwait(false);
                var url = Text(made, "id") is { } id ? $"{Browse(on.ToString())}?focusedCommentId={Uri.EscapeDataString(id)}" : Browse(on.ToString());
                return Filed(work, url, $"Comment on {on}");
            }
            default:
                throw new InvalidOperationException("Jira doesn't take that.");
        }
    }

    private FiledWork Filed(WorkToFile work, string url, string title) =>
        new() { Url = url, Title = title, Source = Key, SourceName = Name, How = work.How, Target = work.Target.ToString() };

    /// <summary>Plain text as an Atlassian document: one paragraph a line, blank lines dropped.</summary>
    internal static object Document(string text) =>
        new
        {
            type = "doc", version = 1,
            content = text.ReplaceLineEndings("\n").Split('\n').Where(l => l.Trim().Length > 0)
                .Select(l => new { type = "paragraph", content = new[] { new { type = "text", text = l } } }).ToArray(),
        };

    // -- Small things --------------------------------------------------------------------------------------------------

    private string Browse(string key) => $"{_site?.AbsoluteUri.TrimEnd('/')}/browse/{Uri.EscapeDataString(key)}";

    private List<string> Projects() => _options.Projects.Split(';', ',', ' ').Select(p => p.Trim()).Where(p => p.Length > 0).ToList();

    /// <summary>A key as it is spelled out: "WID" as "w i d".</summary>
    private static string Spelled(string key) => string.Join(' ', key.ToLowerInvariant().ToCharArray());

    private Task<JsonObject> Get(string path, CancellationToken ct) => Send(HttpMethod.Get, path, body: null, ct);

    private Task<JsonObject> Post(string path, object body, CancellationToken ct) => Send(HttpMethod.Post, path, body, ct);

    private async Task<JsonObject> Send(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        if (_http is null || _site is null)
            throw new InvalidOperationException("No Jira site, email and API token: set them up in Settings.");
        using var request = new HttpRequestMessage(method, new Uri(_site, path)) { Content = body is null ? null : JsonContent.Create(body) };
        using var response = await _http.SendAsync(request, ct).ConfigureAwait(false);
        JsonObject answer;
        try
        {
            answer = await response.Content.ReadFromJsonAsync<JsonObject>(ct).ConfigureAwait(false) ?? [];
        }
        catch (JsonException)
        {
            answer = [];
        }
        if (response.IsSuccessStatusCode)
            return answer;
        var said = (answer["errorMessages"] as JsonArray ?? []).Select(m => m?.ToString()).FirstOrDefault(m => !string.IsNullOrWhiteSpace(m));
        throw new JiraRefusedException(response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => "Jira refused the email and API token: check them in Settings.",
            HttpStatusCode.Forbidden => "Jira's account can't see or do that.",
            HttpStatusCode.NotFound => "Jira doesn't know that.",
            _ => string.Create(CultureInfo.InvariantCulture, $"Jira answered {(int)response.StatusCode}{(said is null ? "" : ": " + said)}."),
        }, response.StatusCode);
    }

    private static string? Text(JsonNode? node, string field) =>
        node?[field] is JsonValue v && v.TryGetValue<string>(out var s) && s.Length > 0 ? s : null;

    private static IEnumerable<JsonObject> Objects(JsonNode? list) => (list as JsonArray ?? []).OfType<JsonObject>();
}
