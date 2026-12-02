using Ollo.Auth;

namespace Ollo.Live;

/// <summary>
/// The page's live audio and the lines back, with the user key, only for a session <c>startLive</c> opened:
/// <list type="bullet">
/// <item><c>POST /live/{id}/audio?after=n</c>: a piece of both sides, 16 kHz 16-bit little-endian, the left side's
/// samples then the right's (same count). Answers the lines from index n on.</item>
/// <item><c>GET /live/{id}/lines?after=n</c>: the same lines, after Stop.</item>
/// </list>
/// Answers <c>{ lines, ended, flags, gist, agenda }</c> (the agenda: <see cref="Agenda.LiveAgendaView"/>, and its routes
/// <see cref="Agenda.LiveAgendaRoutes"/>), or 404 NO_SESSION (never opened, or dropped after two quiet minutes or a restart),
/// 409 ENDED for audio after Stop, 400 BAD_AUDIO.
/// </summary>
public static class LiveAudio
{
    /// <summary>Ten seconds of both sides.</summary>
    public const int MaxPieceBytes = 10 * LiveSession.Rate * 2 * 2;

    public static void MapLiveAudio(this IEndpointRouteBuilder app)
    {
        app.MapPost("/live/{id}/audio", Post).RequireUserKey();
        app.MapGet("/live/{id}/lines", Get).RequireUserKey();
    }

    private static async Task<IResult> Post(string id, int? after, HttpRequest request, LiveSessions sessions, LiveEngine engine, Catalog.MeetingCatalog catalog, TimeProvider clock, CancellationToken ct)
    {
        if (sessions.Find(LiveIds.Normal(id) ?? "") is not { } session)
            return Problem(StatusCodes.Status404NotFound, "NO_SESSION");
        if (session.Ended)
            return Problem(StatusCodes.Status409Conflict, "ENDED");
        if (request.ContentLength is not { } length || length <= 0 || length > MaxPieceBytes || length % 4 != 0)
            return Problem(StatusCodes.Status400BadRequest, "BAD_AUDIO");

        var bytes = new byte[length];
        await request.Body.ReadExactlyAsync(bytes, ct).ConfigureAwait(false);
        var half = bytes.Length / 2;
        // Stopped or dropped while the piece was read: the session takes no more audio.
        if (session.Accept(Samples(bytes.AsSpan(0, half)), Samples(bytes.AsSpan(half))) is not { } finished)
            return session.Ended ? Problem(StatusCodes.Status409Conflict, "ENDED") : Problem(StatusCodes.Status404NotFound, "NO_SESSION");
        engine.Enqueue(finished);
        return await Lines(session, after, catalog, clock, ct).ConfigureAwait(false);
    }

    private static async Task<IResult> Get(string id, int? after, LiveSessions sessions, Catalog.MeetingCatalog catalog, TimeProvider clock, CancellationToken ct) =>
        sessions.Find(LiveIds.Normal(id) ?? "") is { } session
            ? await Lines(session, after, catalog, clock, ct).ConfigureAwait(false)
            : Problem(StatusCodes.Status404NotFound, "NO_SESSION");

    /// <summary>
    /// The lines since <paramref name="after"/>, with your corrections applied like everywhere else, every flagged
    /// moment so far, the latest "so far" and the live agenda (all small, so they are sent whole).
    /// </summary>
    internal static async Task<IResult> Lines(LiveSession session, int? after, Catalog.MeetingCatalog catalog, TimeProvider clock, CancellationToken ct)
    {
        var corrector = await catalog.Corrector(ct).ConfigureAwait(false);
        var all = session.Since(0);
        var lines = all.Skip(Math.Max(0, after ?? 0)).Select(l => l with { Text = corrector.Fix(l.Text) }).ToList();
        var (flags, gist) = session.Notes();
        var agenda = session.Agenda.View(corrector.Fix, clock.GetUtcNow(), all);
        return Results.Json(new { lines, ended = session.Ended, flags, gist, agenda });
    }

    private static float[] Samples(ReadOnlySpan<byte> pcm)
    {
        var samples = new float[pcm.Length / 2];
        for (var i = 0; i < samples.Length; i++)
            samples[i] = (short)(pcm[2 * i] | (pcm[2 * i + 1] << 8)) / 32768F;
        return samples;
    }

    internal static IResult Problem(int status, string problem) => Results.Json(new { problem }, statusCode: status);
}
