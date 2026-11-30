using Ollo.Auth;

namespace Ollo.Live;

/// <summary>
/// The page's live audio and the lines back, with the user key, only for a session <c>startLive</c> opened:
/// <list type="bullet">
/// <item><c>POST /live/{id}/audio?after=n</c>: a piece of both sides, 16 kHz 16-bit little-endian, the left side's
/// samples then the right's (same count). Answers the lines from index n on.</item>
/// <item><c>GET /live/{id}/lines?after=n</c>: the same lines, after Stop.</item>
/// </list>
/// Answers <c>{ lines, ended }</c>, or 404 NO_SESSION (never opened, or dropped after two quiet minutes or a restart),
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

    private static async Task<IResult> Post(string id, int? after, HttpRequest request, LiveSessions sessions, LiveEngine engine, CancellationToken ct)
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
        engine.Enqueue(session.Accept(Samples(bytes.AsSpan(0, half)), Samples(bytes.AsSpan(half))));
        return Lines(session, after);
    }

    private static IResult Get(string id, int? after, LiveSessions sessions) =>
        sessions.Find(LiveIds.Normal(id) ?? "") is { } session
            ? Lines(session, after)
            : Problem(StatusCodes.Status404NotFound, "NO_SESSION");

    private static IResult Lines(LiveSession session, int? after) =>
        Results.Json(new { lines = session.Since(after ?? 0), ended = session.Ended });

    private static float[] Samples(ReadOnlySpan<byte> pcm)
    {
        var samples = new float[pcm.Length / 2];
        for (var i = 0; i < samples.Length; i++)
            samples[i] = (short)(pcm[2 * i] | (pcm[2 * i + 1] << 8)) / 32768F;
        return samples;
    }

    private static IResult Problem(int status, string problem) => Results.Json(new { problem }, statusCode: status);
}
