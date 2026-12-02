using System.Text.Json;
using System.Text.Json.Nodes;
using Ollo.Auth;
using Ollo.Catalog;
using Ollo.Trains.Live.Label;

namespace Ollo.Live.Agenda;

/// <summary>
/// The live agenda's routes, all with the user key, beside <see cref="LiveAudio"/>'s:
/// <list type="bullet">
/// <item><c>GET /live/current</c>: <c>{ id }</c> of the recording being made now (the latest heard, if several), or
/// 404 NO_SESSION. A second window (the Mac app's floating panel, <c>/?view=live-panel</c>) follows it with it.</item>
/// <item><c>POST /live/{id}/agenda</c>, a JSON body of <see cref="AgendaSettings"/>: sets what the page knows (on or
/// off, talk notes, project, type, the event's end, Wrap up).</item>
/// <item><c>POST /live/{id}/agenda/{item}?keep=true|false</c>: keeps or dismisses an item, and records your verdict
/// with the decision that made it (<see cref="LabelLiveItemTrain"/>). 404 NO_ITEM for an item it doesn't have.</item>
/// <item><c>POST /live/{id}/catch-up?from=s</c>: a recap of the lines from <c>s</c> seconds (default: the last 5
/// minutes) to now, made by the chat model as soon as it's free; it comes in the agenda's <c>catchUp</c>. 409 PENDING
/// while one is being made.</item>
/// </list>
/// Each answers what <c>GET /live/{id}/lines</c> does (with <c>after</c> like it), or 404 NO_SESSION, 400 BAD_AGENDA.
/// </summary>
public static class LiveAgendaRoutes
{
    /// <summary>What "Catch me up" covers when no moment is picked.</summary>
    public static readonly TimeSpan CatchUpSpan = TimeSpan.FromMinutes(5);

    public static void MapLiveAgenda(this IEndpointRouteBuilder app)
    {
        app.MapGet("/live/current", Current).RequireUserKey();
        app.MapPost("/live/{id}/agenda", Set).RequireUserKey();
        app.MapPost("/live/{id}/agenda/{item}", Judge).RequireUserKey();
        app.MapPost("/live/{id}/catch-up", CatchUp).RequireUserKey();
    }

    private static IResult Current(LiveSessions sessions) =>
        sessions.All.Where(s => !s.Ended).OrderByDescending(s => s.LastHeard).FirstOrDefault() is { } live
            ? Results.Json(new { id = live.Id })
            : LiveAudio.Problem(StatusCodes.Status404NotFound, "NO_SESSION");

    private static async Task<IResult> Set(string id, int? after, HttpRequest request, LiveSessions sessions, LiveChecks checks, MeetingCatalog catalog, TimeProvider clock, CancellationToken ct)
    {
        if (sessions.Find(LiveIds.Normal(id) ?? "") is not { } session)
            return LiveAudio.Problem(StatusCodes.Status404NotFound, "NO_SESSION");
        if (request.ContentLength is > 4096)
            return LiveAudio.Problem(StatusCodes.Status400BadRequest, "BAD_AGENDA");
        JsonObject? body;
        try
        {
            body = await JsonSerializer.DeserializeAsync<JsonObject>(request.Body, cancellationToken: ct).ConfigureAwait(false);
        }
        catch (JsonException)
        {
            body = null;
        }
        if (body is null || AgendaSettings.Read(body) is not { } settings)
            return LiveAudio.Problem(StatusCodes.Status400BadRequest, "BAD_AGENDA");
        session.Agenda.Apply(settings);
        if (session.Agenda.On)
            await checks.Prepare(session.Agenda, ct).ConfigureAwait(false); // the Brief and the sections show before anyone speaks
        return await LiveAudio.Lines(session, after ?? int.MaxValue, catalog, clock, ct).ConfigureAwait(false);
    }

    private static async Task<IResult> Judge(string id, string item, bool? keep, int? after, LiveSessions sessions, IServiceProvider services, MeetingCatalog catalog, TimeProvider clock, CancellationToken ct)
    {
        if (sessions.Find(LiveIds.Normal(id) ?? "") is not { } session)
            return LiveAudio.Problem(StatusCodes.Status404NotFound, "NO_SESSION");
        if (keep is not { } kept || item.Length > 20)
            return LiveAudio.Problem(StatusCodes.Status400BadRequest, "BAD_AGENDA");
        if (session.Agenda.Judge(item, kept) is not { } judged)
            return LiveAudio.Problem(StatusCodes.Status404NotFound, "NO_ITEM");
        if (judged.Run is { } run)
            await services.GetRequiredService<ILabelLiveItemTrain>()
                .Run(new LiveItemLabel { Run = run, Kind = judged.Kind, Status = judged.Status, Keep = kept }, ct)
                .ConfigureAwait(false);
        return await LiveAudio.Lines(session, after ?? int.MaxValue, catalog, clock, ct).ConfigureAwait(false);
    }

    private static async Task<IResult> CatchUp(string id, double? from, int? after, LiveSessions sessions, LiveTagger tagger, MeetingCatalog catalog, TimeProvider clock, CancellationToken ct)
    {
        if (sessions.Find(LiveIds.Normal(id) ?? "") is not { } session)
            return LiveAudio.Problem(StatusCodes.Status404NotFound, "NO_SESSION");
        if (from is { } f && (!double.IsFinite(f) || f < 0))
            return LiveAudio.Problem(StatusCodes.Status400BadRequest, "BAD_AGENDA");
        var lines = session.Since(0);
        var end = lines.Count == 0 ? 0 : lines.Max(l => l.End);
        if (!tagger.CatchUp(session, from ?? Math.Max(0, end - CatchUpSpan.TotalSeconds)))
            return LiveAudio.Problem(StatusCodes.Status409Conflict, "PENDING");
        return await LiveAudio.Lines(session, after ?? int.MaxValue, catalog, clock, ct).ConfigureAwait(false);
    }
}
