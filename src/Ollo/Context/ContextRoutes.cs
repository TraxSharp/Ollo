using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ollo.Auth;
using Ollo.Catalog;
using Ollo.Live;

namespace Ollo.Context;

/// <summary>
/// The context sources' routes, all with the user key:
/// <list type="bullet">
/// <item><c>GET /context</c>: <c>{ sources }</c>, each source as Settings shows it (<see cref="ContextSourceState"/>).</item>
/// <item><c>POST /context/{source}/sign-in</c>: starts the source's sign-in (a context server's device sign-in): its state,
/// with the link to open and the code to check. <c>DELETE</c> signs out. 404 NO_SOURCE, 409 NOT_SET_UP.</item>
/// <item><c>GET /context/brief</c> (<c>?repo=owner/name</c>, repeated, for only those; <c>&amp;fresh=true</c> to ask again):
/// what waits on you in every source that gives briefs (<see cref="ContextBrief"/>), kept <see cref="ContextSources.BriefFor"/>.</item>
/// <item><c>POST /live/{id}/context</c>, <c>{ "ref": "owner/repo#238" }</c> (or <c>repo#238</c>, <c>repo 238</c>): puts an
/// issue or pull request on the live agenda by hand. 400 BAD_REF, 422 UNKNOWN_REPO.</item>
/// <item><c>POST /live/{id}/context/{item}/refresh</c>: asks the sources again.</item>
/// <item><c>POST /live/{id}/context/{item}/answer</c>, <c>{ "source": "server:tracker.example.org", "answer": "…" }</c> or, for a
/// question of several parts, <c>"answers": [{ "selected": ["label"], "other": "words" }, …]</c>: answers the question
/// a source waits on (a design review's) as you, then asks again (after a failure too). 400 BAD_ANSWER, 409 NO_QUESTION, 502 FAILED.</item>
/// </list>
/// The live ones answer what <c>GET /live/{id}/lines</c> does (with <c>after</c> like it), or 404 NO_SESSION / NO_ITEM.
/// </summary>
public static class ContextRoutes
{
    public static void MapContext(this IEndpointRouteBuilder app)
    {
        app.MapGet("/context", States).RequireUserKey();
        app.MapGet("/context/brief", Brief).RequireUserKey();
        app.MapPost("/context/{source}/sign-in", SignIn).RequireUserKey();
        app.MapDelete("/context/{source}/sign-in", SignOut).RequireUserKey();
        app.MapPost("/live/{id}/context", Add).RequireUserKey();
        app.MapPost("/live/{id}/context/{item}/refresh", Refresh).RequireUserKey();
        app.MapPost("/live/{id}/context/{item}/confirm", Confirm).RequireUserKey();
        app.MapPost("/live/{id}/context/{item}/answer", Answer).RequireUserKey();
    }

    private static async Task<IResult> States(ContextSources sources, CancellationToken ct) =>
        Results.Json(new { sources = await sources.States(ct).ConfigureAwait(false) });

    private static async Task<IResult> Brief(HttpRequest request, ContextSources sources, CancellationToken ct)
    {
        var repositories = request.Query["repo"]
            .OfType<string>()
            .Select(r => r.Trim())
            .Where(r => r.Length <= 200 && r.Split('/') is [{ Length: > 0 }, { Length: > 0 }])
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(20)
            .ToList();
        var fresh = string.Equals(request.Query["fresh"], "true", StringComparison.OrdinalIgnoreCase);
        return Results.Json(await sources.Brief(new BriefAsk(repositories), ct, fresh).ConfigureAwait(false));
    }

    private static async Task<IResult> SignIn(string source, ContextSources sources, CancellationToken ct)
    {
        if (sources.Find(source) is not ISignsIn signing)
            return LiveAudio.Problem(StatusCodes.Status404NotFound, "NO_SOURCE");
        if (!signing.CanSignIn)
            return LiveAudio.Problem(StatusCodes.Status409Conflict, "NOT_SET_UP");
        try
        {
            await signing.StartSignIn(ct).ConfigureAwait(false);
        }
        catch (Exception e) when (e is HttpRequestException or InvalidOperationException)
        {
            return Results.Json(new { problem = "FAILED", message = e.Message }, statusCode: StatusCodes.Status502BadGateway);
        }
        return Results.Json(await ((IContextSource)signing).State(ct).ConfigureAwait(false));
    }

    private static async Task<IResult> SignOut(string source, ContextSources sources, CancellationToken ct)
    {
        if (sources.Find(source) is not ISignsIn signing)
            return LiveAudio.Problem(StatusCodes.Status404NotFound, "NO_SOURCE");
        await signing.SignOut(ct).ConfigureAwait(false);
        sources.Forget();
        return Results.Json(await ((IContextSource)signing).State(ct).ConfigureAwait(false));
    }

    private static async Task<IResult> Add(string id, int? after, HttpRequest request, LiveSessions sessions, ContextSources sources, MeetingCatalog catalog, TimeProvider clock, CancellationToken ct)
    {
        if (sessions.Find(LiveIds.Normal(id) ?? "") is not { } session)
            return LiveAudio.Problem(StatusCodes.Status404NotFound, "NO_SESSION");
        var said = (await Body(request, ct).ConfigureAwait(false))?["ref"]?.GetValue<string>();
        if (said is null || said.Length > 200)
            return LiveAudio.Problem(StatusCodes.Status400BadRequest, "BAD_REF");
        var target = Parse(said, await sources.Names(ct).ConfigureAwait(false), session.ContextFocus, out var problem);
        if (target is null)
            return LiveAudio.Problem(problem is "UNKNOWN_REPO" ? StatusCodes.Status422UnprocessableEntity : StatusCodes.Status400BadRequest, problem);
        // A Keep-local recording's card is never looked up: it shows only what earlier meetings said.
        if (await catalog.KeepsLocal(session.Agenda.ProjectKey, ct).ConfigureAwait(false))
            LiveContext.AddLocal(session.Agenda, target, said, at: null);
        else
            await LiveContext.Add(session.Agenda, sources, target, said, at: null, ct).ConfigureAwait(false);
        return await LiveAudio.Lines(session, after ?? int.MaxValue, catalog, clock, ct).ConfigureAwait(false);
    }

    private static async Task<IResult> Refresh(string id, string item, int? after, LiveSessions sessions, ContextSources sources, MeetingCatalog catalog, TimeProvider clock, CancellationToken ct)
    {
        if (sessions.Find(LiveIds.Normal(id) ?? "") is not { } session)
            return LiveAudio.Problem(StatusCodes.Status404NotFound, "NO_SESSION");
        if (session.Agenda.ContextItem(item) is not { } found || Key(found.Ref) is not { } target)
            return LiveAudio.Problem(StatusCodes.Status404NotFound, "NO_ITEM");
        if (await catalog.KeepsLocal(session.Agenda.ProjectKey, ct).ConfigureAwait(false))
            return LiveAudio.Problem(StatusCodes.Status409Conflict, "KEEPS_LOCAL");
        await LiveContext.Fill(session.Agenda, sources, item, target, fresh: true, ct).ConfigureAwait(false);
        return await LiveAudio.Lines(session, after ?? int.MaxValue, catalog, clock, ct).ConfigureAwait(false);
    }

    /// <summary>Confirms a card suggested from what was said, and looks it up.</summary>
    private static async Task<IResult> Confirm(string id, string item, int? after, LiveSessions sessions, ContextSources sources, MeetingCatalog catalog, TimeProvider clock, CancellationToken ct)
    {
        if (sessions.Find(LiveIds.Normal(id) ?? "") is not { } session)
            return LiveAudio.Problem(StatusCodes.Status404NotFound, "NO_SESSION");
        if (session.Agenda.ContextItem(item) is not { } found || Key(found.Ref) is not { } target)
            return LiveAudio.Problem(StatusCodes.Status404NotFound, "NO_ITEM");
        if (await catalog.KeepsLocal(session.Agenda.ProjectKey, ct).ConfigureAwait(false))
            return LiveAudio.Problem(StatusCodes.Status409Conflict, "KEEPS_LOCAL");
        if (!await LiveContext.Confirm(session.Agenda, sources, item, target, ct).ConfigureAwait(false))
            return LiveAudio.Problem(StatusCodes.Status409Conflict, "NOT_SUGGESTED");
        return await LiveAudio.Lines(session, after ?? int.MaxValue, catalog, clock, ct).ConfigureAwait(false);
    }

    private static async Task<IResult> Answer(string id, string item, int? after, HttpRequest request, LiveSessions sessions, ContextSources sources, MeetingCatalog catalog, TimeProvider clock, ILoggerFactory logs, CancellationToken ct)
    {
        if (sessions.Find(LiveIds.Normal(id) ?? "") is not { } session)
            return LiveAudio.Problem(StatusCodes.Status404NotFound, "NO_SESSION");
        if (session.Agenda.ContextItem(item) is not { } found || Key(found.Ref) is not { } target)
            return LiveAudio.Problem(StatusCodes.Status404NotFound, "NO_ITEM");
        if (await catalog.KeepsLocal(session.Agenda.ProjectKey, ct).ConfigureAwait(false))
            return LiveAudio.Problem(StatusCodes.Status409Conflict, "KEEPS_LOCAL");
        var body = await Body(request, ct).ConfigureAwait(false);
        var key = body?["source"]?.GetValue<string>();
        if (key is null)
            return LiveAudio.Problem(StatusCodes.Status400BadRequest, "BAD_ANSWER");
        if (sources.Find(key) is not IAnswersQuestions answering || found.Card?.Facets.FirstOrDefault(f => string.Equals(f.Source, key, StringComparison.Ordinal))?.Question is not { } question)
            return LiveAudio.Problem(StatusCodes.Status409Conflict, "NO_QUESTION");
        if (Answers(body, question) is not { } answers)
            return LiveAudio.Problem(StatusCodes.Status400BadRequest, "BAD_ANSWER");
        try
        {
            await answering.Answer(question, answers, ct).ConfigureAwait(false);
        }
        catch (Exception e) when (e is HttpRequestException or InvalidOperationException)
        {
            logs.CreateLogger(typeof(ContextRoutes)).LogWarning(e, "Answering {Source}'s question on {Ref} failed", key, target);
            // The question may have changed or been answered elsewhere: the card is read again, so it shows what waits now.
            await LiveContext.Fill(session.Agenda, sources, item, target, fresh: true, ct).ConfigureAwait(false);
            return Results.Json(new { problem = "FAILED", message = e.Message }, statusCode: StatusCodes.Status502BadGateway);
        }
        await LiveContext.Fill(session.Agenda, sources, item, target, fresh: true, ct).ConfigureAwait(false);
        return await LiveAudio.Lines(session, after ?? int.MaxValue, catalog, clock, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// The answers in a body: <c>answers</c>, one <c>{ selected: [labels], other }</c> per part of the question, or a single
    /// <c>answer</c> (an option's label, or words). Null when they don't fit the question: the wrong count, an option it
    /// doesn't offer, nothing said, or too long.
    /// </summary>
    public static IReadOnlyList<ContextAnswer>? Answers(JsonObject? body, ContextQuestion question)
    {
        var answers = new List<ContextAnswer>();
        if (body?["answers"] is JsonArray list)
        {
            foreach (var item in list)
            {
                var selected = (item?["selected"] as JsonArray ?? []).Select(l => l is JsonValue v && v.TryGetValue<string>(out var t) ? t : null).OfType<string>().ToList();
                var other = item?["other"] is JsonValue o && o.TryGetValue<string>(out var w) && w.Trim().Length > 0 ? w.Trim() : null;
                answers.Add(new ContextAnswer(selected, other));
            }
        }
        else if (body?["answer"] is JsonValue single && single.TryGetValue<string>(out var text) && text.Trim().Length > 0)
            answers.Add(question.Options.Any(o => string.Equals(o.Label, text.Trim(), StringComparison.Ordinal)) ? ContextAnswer.Option(text.Trim()) : ContextAnswer.Words(text.Trim()));
        if (answers.Count != question.Answers || answers.Exists(a => a.Selected.Count == 0 && a.Other is null))
            return null;
        if (answers.Sum(a => (a.Other?.Length ?? 0) + a.Selected.Sum(l => l.Length)) > 4000)
            return null;
        for (var i = 0; i < answers.Count; i++)
        {
            var offered = question.Parts.Count > 0 ? question.Parts[i].Options : question.Options;
            var multi = question.Parts.Count > 0 && question.Parts[i].MultiSelect;
            if (answers[i].Selected.Any(l => !offered.Any(o => string.Equals(o.Label, l, StringComparison.Ordinal))) || (!multi && answers[i].Selected.Count > 1))
                return null;
        }
        return answers;
    }

    /// <summary>
    /// A reference as typed: <c>owner/repo#238</c>, <c>repo#238</c>, <c>repo 238</c>, <c>repo PR 238</c>, or <c>#238</c>
    /// in the repository last named. <paramref name="problem"/> is BAD_REF or UNKNOWN_REPO when there is none.
    /// </summary>
    public static ContextRef? Parse(string said, RepositoryNames names, KnownRepository? focus, out string problem)
    {
        problem = "BAD_REF";
        var text = said.Trim();
        var hash = text.LastIndexOfAny(['#', ' ']);
        if (hash < 0 || !int.TryParse(text[(hash + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number <= 0)
            return null;
        var repo = text[..hash].Trim();
        foreach (var kind in new[] { " pull request", " pr", " issue" })
            if (repo.EndsWith(kind, StringComparison.OrdinalIgnoreCase))
                repo = repo[..^kind.Length].Trim();
        if (repo.Length == 0)
            return focus is null ? null : new ContextRef(focus.Owner, focus.Repo, number);
        if (repo.Split('/') is [var owner, var name] && owner.Length > 0 && name.Length > 0)
            return new ContextRef(owner, name, number);
        var words = ContextSpotter.Words(repo);
        if (names.Longest(words, 0) is { } known && known.Words == words.Count)
            return new ContextRef(known.Repository.Owner, known.Repository.Repo, number);
        problem = "UNKNOWN_REPO";
        return null;
    }

    private static ContextRef? Key(string key)
    {
        var hash = key.LastIndexOf('#');
        return hash > 0 && key[..hash].Split('/') is [var owner, var repo] && int.TryParse(key[(hash + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var n)
            ? new ContextRef(owner, repo, n)
            : null;
    }

    /// <summary>The request's JSON object, or null when it is missing, too long or not one.</summary>
    internal static async Task<JsonObject?> Body(HttpRequest request, CancellationToken ct)
    {
        if (request.ContentLength is > 8192)
            return null;
        try
        {
            return await JsonSerializer.DeserializeAsync<JsonObject>(request.Body, cancellationToken: ct).ConfigureAwait(false);
        }
        catch (JsonException)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}
