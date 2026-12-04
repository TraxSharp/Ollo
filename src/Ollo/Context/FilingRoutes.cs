using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json.Nodes;
using Ollo.Audio;
using Ollo.Auth;
using Ollo.Catalog;
using Ollo.Live;
using Ollo.Machines;
using Ollo.Summaries;
using Ollo.Trains.Filing;
using Ollo.Trains.Transcribe;

namespace Ollo.Context;

/// <summary>
/// Filing a meeting's action items and decisions out to the context sources that take work (<see cref="IFilesWork"/>),
/// all with the user key. Nothing is ever filed but by one of these, and the page sends one only when you press Send.
/// <list type="bullet">
/// <item><c>POST /live/{id}/agenda/{item}/filing</c> (a live action or decision) and <c>POST /meetings/{sha256}/filing</c>,
/// <c>{ "kind": "action", "text": "…" }</c> (a saved meeting's): what it can become, <see cref="FilingOptions"/>.</item>
/// <item><c>POST /live/{id}/agenda/{item}/file</c> and <c>POST /meetings/{sha256}/file</c>, with <c>{ "source", "how",
/// "target", "title" }</c> (and the item's <c>kind</c> and <c>text</c> for a saved meeting): files it. The live one
/// answers what <c>GET /live/{id}/lines</c> does, the item then carrying where it was filed; the other
/// <c>{ filed, all }</c>, recorded with the meeting (its entry's <c>filed</c>).</item>
/// <item><c>GET /meetings/{sha256}/filed</c>: <c>{ filed }</c>, what of the meeting was filed where.</item>
/// </list>
/// A live one may also carry <c>meeting</c>, the title the page knows (its calendar event's). Problems: 404
/// NO_SESSION, NO_ITEM, NO_MEETING; 400 BAD_ITEM, BAD_TARGET, BAD_TITLE; 409 KEEPS_LOCAL (a Keep-local project's
/// meetings are never filed out), ALREADY_FILED (to that source already, or being filed there now), NO_OPTION (the
/// source isn't set up, or doesn't take that), TOO_MANY_FILED; 502 FAILED with the source's message.
/// </summary>
public static class FilingRoutes
{
    /// <summary>The most issues and pull requests offered as targets, the latest named first.</summary>
    public const int MostRefs = 12;

    /// <summary>The most repositories offered as targets.</summary>
    public const int MostRepositories = 500;

    public const int MostTitle = 200;

    private const string Untitled = "Untitled meeting";

    /// <summary>Saved meetings' items being filed now, so a second click doesn't file one twice.</summary>
    private static readonly ConcurrentDictionary<string, byte> Filing = new(StringComparer.Ordinal);

    public static void MapFiling(this IEndpointRouteBuilder app)
    {
        app.MapPost("/live/{id}/agenda/{item}/filing", LiveOptions).RequireUserKey();
        app.MapPost("/live/{id}/agenda/{item}/file", LiveFile).RequireUserKey();
        app.MapPost("/meetings/{sha256}/filing", MeetingOptions).RequireUserKey();
        app.MapPost("/meetings/{sha256}/file", MeetingFile).RequireUserKey();
        app.MapGet("/meetings/{sha256}/filed", MeetingFiled).RequireUserKey();
    }

    // -- Live ---------------------------------------------------------------------------------------------------------

    private static async Task<IResult> LiveOptions(string id, string item, HttpRequest request, LiveSessions sessions, ContextSources sources, MeetingCatalog catalog, TimeProvider clock, ILoggerFactory logs, CancellationToken ct)
    {
        if (sessions.Find(LiveIds.Normal(id) ?? "") is not { } session)
            return LiveAudio.Problem(StatusCodes.Status404NotFound, "NO_SESSION");
        if (session.Agenda.WorkItem(item) is not { } found)
            return LiveAudio.Problem(StatusCodes.Status404NotFound, "NO_ITEM");
        if (await catalog.KeepsLocal(session.Agenda.ProjectKey, ct).ConfigureAwait(false))
            return LiveAudio.Problem(StatusCodes.Status409Conflict, "KEEPS_LOCAL");
        var body = await ContextRoutes.Body(request, ct).ConfigureAwait(false);
        var work = LiveWork(found, await catalog.Corrector(ct).ConfigureAwait(false), Text(body, "meeting"), clock);
        var refs = session.Agenda.ContextRefs().Select(r => FilingTarget.Parse(r)?.Ref).OfType<ContextRef>();
        return Results.Json(await Options(work, found.Filed, refs, sources, ct, logs.CreateLogger(typeof(FilingRoutes))).ConfigureAwait(false));
    }

    private static async Task<IResult> LiveFile(string id, string item, int? after, HttpRequest request, LiveSessions sessions, ContextSources sources, MeetingCatalog catalog, TimeProvider clock, ILoggerFactory logs, CancellationToken ct)
    {
        if (sessions.Find(LiveIds.Normal(id) ?? "") is not { } session)
            return LiveAudio.Problem(StatusCodes.Status404NotFound, "NO_SESSION");
        if (session.Agenda.WorkItem(item) is not { } found)
            return LiveAudio.Problem(StatusCodes.Status404NotFound, "NO_ITEM");
        if (await catalog.KeepsLocal(session.Agenda.ProjectKey, ct).ConfigureAwait(false))
            return LiveAudio.Problem(StatusCodes.Status409Conflict, "KEEPS_LOCAL");
        var body = await ContextRoutes.Body(request, ct).ConfigureAwait(false);
        var work = LiveWork(found, await catalog.Corrector(ct).ConfigureAwait(false), Text(body, "meeting"), clock);
        var (refused, source, choice) = await Pick(body, work, sources, ct).ConfigureAwait(false);
        if (refused is not null || source is null || choice is null)
            return refused ?? LiveAudio.Problem(StatusCodes.Status409Conflict, "NO_OPTION");
        if (!session.Agenda.StartFiling(item, source.Key))
            return LiveAudio.Problem(StatusCodes.Status409Conflict, "ALREADY_FILED");
        FiledWork? filed = null;
        try
        {
            filed = (await ((IFilesWork)source).File(choice, ct).ConfigureAwait(false)) with { At = clock.GetUtcNow() };
        }
        catch (Exception e) when (e is HttpRequestException or InvalidOperationException)
        {
            logs.CreateLogger(typeof(FilingRoutes)).LogWarning(e, "Filing a live {Kind} to {Source} failed", work.Kind, source.Name);
            return Failed(e);
        }
        finally
        {
            session.Agenda.EndFiling(item, source.Key, filed);
        }
        return await LiveAudio.Lines(session, after ?? int.MaxValue, catalog, clock, ct).ConfigureAwait(false);
    }

    /// <summary>A live item as it is filed: the words heard (corrected), its owner when it's you, and its lines quoted.</summary>
    internal static WorkToFile LiveWork((string Kind, string Text, string Status, string? Lines, IReadOnlyList<FiledWork> Filed) item, Corrector corrector, string? meeting, TimeProvider clock) =>
        new()
        {
            Kind = item.Kind,
            Text = corrector.Fix(item.Text),
            Owner = string.Equals(item.Status, "You", StringComparison.Ordinal) ? "You" : null,
            Evidence = (item.Lines ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).TakeLast(FilingText.MostQuotes).Select(corrector.Fix).ToList(),
            Meeting = string.IsNullOrWhiteSpace(meeting) ? Untitled : FilingText.Cut(FilingText.Flat(meeting), EntryLimits.Title),
            Date = clock.GetUtcNow(),
        };

    // -- Saved meetings -----------------------------------------------------------------------------------------------

    private static async Task<IResult> MeetingOptions(string sha256, HttpRequest request, MeetingCatalog catalog, MeetingPaths paths, ContextSources sources, ILoggerFactory logs, CancellationToken ct)
    {
        if (await Saved(sha256, request, catalog, paths, ct).ConfigureAwait(false) is not { } saved)
            return LiveAudio.Problem(StatusCodes.Status404NotFound, "NO_ITEM");
        if (saved.Problem is { } problem)
            return problem;
        var refs = await Spotted(sha256, saved.Lines, sources, ct).ConfigureAwait(false);
        return Results.Json(await Options(saved.Work, Filed(saved.Entry, saved.Work), refs, sources, ct, logs.CreateLogger(typeof(FilingRoutes))).ConfigureAwait(false));
    }

    private static async Task<IResult> MeetingFile(string sha256, HttpRequest request, MeetingCatalog catalog, MeetingPaths paths, ContextSources sources, IRecordFiledTrain record, TimeProvider clock, ILoggerFactory logs, CancellationToken ct)
    {
        if (await Saved(sha256, request, catalog, paths, ct).ConfigureAwait(false) is not { } saved)
            return LiveAudio.Problem(StatusCodes.Status404NotFound, "NO_ITEM");
        if (saved.Problem is { } problem)
            return problem;
        var work = saved.Work;
        var (refused, source, choice) = await Pick(saved.Body, work, sources, ct).ConfigureAwait(false);
        if (refused is not null || source is null || choice is null)
            return refused ?? LiveAudio.Problem(StatusCodes.Status409Conflict, "NO_OPTION");
        var before = saved.Entry?.Filed ?? [];
        if (before.Length >= EntryLimits.Filed)
            return LiveAudio.Problem(StatusCodes.Status409Conflict, "TOO_MANY_FILED");
        var key = string.Join('\n', sha256, work.Kind, work.Text.Trim().ToLowerInvariant(), source.Key);
        if (Filed(saved.Entry, work).Exists(f => string.Equals(f.Source, source.Key, StringComparison.Ordinal)) || !Filing.TryAdd(key, 0))
            return LiveAudio.Problem(StatusCodes.Status409Conflict, "ALREADY_FILED");
        var log = logs.CreateLogger(typeof(FilingRoutes));
        try
        {
            FiledWork filed;
            try
            {
                filed = (await ((IFilesWork)source).File(choice, ct).ConfigureAwait(false)) with { At = clock.GetUtcNow() };
            }
            catch (Exception e) when (e is HttpRequestException or InvalidOperationException)
            {
                log.LogWarning(e, "Filing a meeting's {Kind} to {Source} failed", work.Kind, source.Name);
                return Failed(e);
            }
            var item = Item(work, filed);
            // Filed already: what's left is to remember it. If that is refused, the link still comes back to be shown.
            var answer = await record.Run(new RecordFiledCommand { Sha256 = sha256, Filed = item }, ct).ConfigureAwait(false);
            if (answer.Problem is { } kept)
                log.LogWarning("Filed a meeting's {Kind} to {Source}, but recording it was refused: {Problem}", work.Kind, source.Name, kept);
            var all = (await catalog.EntryOfMeeting(sha256, ct).ConfigureAwait(false))?.Filed ?? [.. before, item];
            return Results.Json(new { filed = item, all, problem = answer.Problem });
        }
        finally
        {
            Filing.TryRemove(key, out _);
        }
    }

    private static async Task<IResult> MeetingFiled(string sha256, MeetingCatalog catalog, CancellationToken ct)
    {
        if (!MeetingPaths.IsSha256(sha256))
            return LiveAudio.Problem(StatusCodes.Status404NotFound, "NO_MEETING");
        return Results.Json(new { filed = (await catalog.EntryOfMeeting(sha256, ct).ConfigureAwait(false))?.Filed ?? [] });
    }

    /// <summary>A saved meeting's item, by its kind and text as the summary shows them (corrected).</summary>
    private sealed record SavedItem(WorkToFile Work, EntryContext? Entry, IReadOnlyList<TranscriptLine> Lines, JsonObject? Body, IResult? Problem = null);

    /// <summary>
    /// The item the body names in the meeting's summary, with its owner (by the name you gave the speaker), the turns
    /// it cites (only those) and the meeting's title and day; or a problem; null when the summary has no such item.
    /// </summary>
    private static async Task<SavedItem?> Saved(string sha256, HttpRequest request, MeetingCatalog catalog, MeetingPaths paths, CancellationToken ct)
    {
        WorkToFile none = new() { Kind = "", Text = "", Meeting = "", Date = default };
        if (!MeetingPaths.IsSha256(sha256))
            return new SavedItem(none, Entry: null, [], Body: null, LiveAudio.Problem(StatusCodes.Status404NotFound, "NO_MEETING"));
        var body = await ContextRoutes.Body(request, ct).ConfigureAwait(false);
        var kind = Text(body, "kind");
        var text = Text(body, "text");
        if (!WorkKinds.IsKind(kind) || text is null || text.Length > EntryLimits.Mark)
            return new SavedItem(none, Entry: null, [], body, LiveAudio.Problem(StatusCodes.Status400BadRequest, "BAD_ITEM"));
        if (await catalog.StateOfMeeting(sha256, ct).ConfigureAwait(false) is null)
            return new SavedItem(none, Entry: null, [], body, LiveAudio.Problem(StatusCodes.Status404NotFound, "NO_MEETING"));
        var entry = await catalog.EntryOfMeeting(sha256, ct).ConfigureAwait(false);
        if (await catalog.KeepsLocal(entry?.ProjectKey, ct).ConfigureAwait(false))
            return new SavedItem(none, entry, [], body, LiveAudio.Problem(StatusCodes.Status409Conflict, "KEEPS_LOCAL"));
        var corrector = await catalog.Corrector(ct).ConfigureAwait(false);
        if (corrector.Fix(await Stored.Read(paths.Summary(sha256), ct).ConfigureAwait(false)) is not { } summary)
            return null;
        var notes = summary.Notes;
        string? owner = null;
        Evidence? evidence;
        if (string.Equals(kind, WorkKinds.Action, StringComparison.Ordinal))
        {
            if (notes.ActionItems.FirstOrDefault(a => Reviewing.Same(a.Task, text)) is not { } action)
                return null;
            (text, evidence) = (action.Task.Trim(), action.Evidence);
            owner = string.Equals(action.Owner, "Unassigned", StringComparison.Ordinal) ? null : SpeakerName.For(entry?.SpeakerNames, action.Owner);
        }
        else
        {
            var at = notes.Decisions.ToList().FindIndex(d => Reviewing.Same(d, text));
            if (at < 0)
                return null;
            (text, evidence) = (notes.Decisions[at].Trim(), notes.EvidenceOfDecision(at));
        }
        var lines = corrector.Fix(await StoredTranscript.Read(paths.TranscriptJson(sha256), ct).ConfigureAwait(false));
        var turns = NotesPrompt.Turns(lines);
        var quoted = (evidence?.Turns ?? []).Where(t => t >= 1 && t <= turns.Count).Distinct().Order()
            .Select(t => turns[t - 1]).Select(t => $"{SpeakerName.For(entry?.SpeakerNames, t.Speaker)}: {t.Text}").ToList();
        var date = DateTimeOffset.TryParse(entry?.RecordedAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var recorded) ? recorded : summary.MadeAt;
        var work = new WorkToFile
        {
            Kind = kind, Text = text, Owner = owner, Evidence = quoted, Date = date,
            Meeting = FilingText.Flat(entry?.Title is { Length: > 0 } title ? title : notes.Title is { Length: > 0 } suggested ? suggested : Untitled),
        };
        return new SavedItem(work, entry, lines, body);
    }

    /// <summary>The issues and pull requests named in the meeting's transcript, read for the names the sources know (no model).</summary>
    private static async Task<IEnumerable<ContextRef>> Spotted(string sha256, IReadOnlyList<TranscriptLine> lines, ContextSources sources, CancellationToken ct)
    {
        if (!sources.Any || lines.Count == 0)
            return [];
        var names = await sources.Names(ct).ConfigureAwait(false);
        var (found, _) = ContextSpotter.Spot(string.Join(' ', lines.Select(l => l.Text)), names, focus: null);
        return found.Select(f => f.Ref).Reverse().DistinctBy(r => r.Key, StringComparer.Ordinal).Take(MostRefs).ToList();
    }

    private static List<FiledWork> Filed(EntryContext? entry, WorkToFile work) =>
        (entry?.Filed ?? [])
            .Where(f => string.Equals(f.Kind, work.Kind, StringComparison.Ordinal) && Reviewing.Same(f.Text, work.Text))
            .Select(f => new FiledWork
            {
                Url = f.Url, Title = f.Title, Source = f.Source, SourceName = f.SourceName, How = f.How, Target = f.Target,
                At = DateTimeOffset.TryParse(f.At, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at) ? at : default,
            })
            .ToList();

    private static FiledItem Item(WorkToFile work, FiledWork filed) =>
        new()
        {
            Kind = work.Kind, Text = work.Text, Source = filed.Source, SourceName = filed.SourceName, How = filed.How, Target = filed.Target,
            Url = FilingText.Cut(filed.Url, 2000), Title = FilingText.Cut(filed.Title, 300), At = filed.At.ToString("O", CultureInfo.InvariantCulture),
        };

    // -- Both ---------------------------------------------------------------------------------------------------------

    /// <summary>
    /// What the item can become: every set-up source's ways, each with the text it would send, except at a source it
    /// was filed to already; the issues and pull requests to put it on (the meeting's, latest first), and the
    /// repositories to put it in (theirs first, then every one the sources know).
    /// </summary>
    internal static async Task<FilingOptions> Options(WorkToFile work, IReadOnlyList<FiledWork> filed, IEnumerable<ContextRef> refs, ContextSources sources, CancellationToken ct, ILogger? log = null)
    {
        var named = refs.DistinctBy(r => r.Key, StringComparer.Ordinal).Take(MostRefs).ToList();
        var known = sources.Any ? (await sources.Names(ct).ConfigureAwait(false)).All : [];
        var repositories = named.Select(r => r.Repository).Concat(known.Select(r => r.Repository))
            .Distinct(StringComparer.OrdinalIgnoreCase).Take(MostRepositories).ToList();
        var options = new List<FilingChoice>();
        foreach (var s in sources.All.Where(s => s.Configured && s is IFilesWork && !filed.Any(f => string.Equals(f.Source, s.Key, StringComparison.Ordinal))))
        {
            IReadOnlyList<FilingOption> offers;
            try
            {
                offers = await ((IFilesWork)s).Offers(work.Kind, ct).ConfigureAwait(false);
            }
            catch (Exception e) when (e is HttpRequestException or InvalidOperationException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                // A source that can't say what it takes is left out of the picker; the others are still offered.
                log?.LogWarning(e, "{Source} didn't say what it takes", s.Name);
                continue;
            }
            options.AddRange(offers.Select(o => new FilingChoice
            {
                Source = s.Key, SourceName = s.Name, How = o.How, Name = o.Name, OnRef = o.OnRef, Titled = o.Titled,
                Body = FilingText.Body(work with { How = o.How }, o),
            }));
        }
        return new FilingOptions
        {
            Kind = work.Kind, Text = work.Text, Title = FilingText.Title(work.Kind, work.Text), Meeting = work.Meeting, Date = FilingText.Day(work.Date),
            Filed = filed, Options = options, Refs = named.Select(r => r.ToString()).ToList(), Repositories = repositories,
        };
    }

    /// <summary>
    /// The source and the work as the body picks them (<c>source</c>, <c>how</c>, <c>target</c>, <c>title</c>), or why
    /// not: a source not set up or not taking that, a target of the wrong sort, a title missing or too long.
    /// </summary>
    private static async Task<(IResult? Refused, IContextSource? Source, WorkToFile? Work)> Pick(JsonObject? body, WorkToFile work, ContextSources sources, CancellationToken ct)
    {
        if (sources.Find(Text(body, "source") ?? "") is not { Configured: true } source || source is not IFilesWork filer)
            return (LiveAudio.Problem(StatusCodes.Status409Conflict, "NO_OPTION"), null, null);
        var how = Text(body, "how");
        IReadOnlyList<FilingOption> offers;
        try
        {
            offers = await filer.Offers(work.Kind, ct).ConfigureAwait(false);
        }
        catch (Exception e) when (e is HttpRequestException or InvalidOperationException)
        {
            return (Failed(e), null, null);
        }
        if (offers.FirstOrDefault(o => string.Equals(o.How, how, StringComparison.Ordinal)) is not { } option)
            return (LiveAudio.Problem(StatusCodes.Status409Conflict, "NO_OPTION"), null, null);
        if (FilingTarget.Parse(Text(body, "target")) is not { } target || option.OnRef != (target.Ref is not null)
            || !source.Knows(target.Ref ?? new ContextRef(target.Repository?.Owner ?? "", target.Repository?.Repo ?? "", 1)))
            return (LiveAudio.Problem(StatusCodes.Status400BadRequest, "BAD_TARGET"), null, null);
        var title = FilingText.Flat(Text(body, "title") ?? "");
        if (option.Titled && title.Length is 0 or > MostTitle)
            return (LiveAudio.Problem(StatusCodes.Status400BadRequest, "BAD_TITLE"), null, null);
        return (null, source, work with { How = option.How, Target = target, Title = option.Titled ? title : "" });
    }

    private static IResult Failed(Exception e) => Results.Json(new { problem = "FAILED", message = e.Message }, statusCode: StatusCodes.Status502BadGateway);

    private static string? Text(JsonObject? body, string field) =>
        body?[field] is JsonValue value && value.TryGetValue<string>(out var text) ? text.Trim() : null;
}
