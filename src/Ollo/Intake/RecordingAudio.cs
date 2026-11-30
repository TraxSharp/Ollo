using Ollo.Audio;
using Ollo.Auth;
using Ollo.Catalog;
using Ollo.Machines;
using Microsoft.AspNetCore.StaticFiles;

namespace Ollo.Intake;

/// <summary>
/// <c>GET /recordings/{sha256}/audio</c>, user key: a meeting's recording, for playback on the page. There is one only
/// when the app keeps audio (<see cref="OlloOptions.KeepAudio"/>); otherwise it was deleted once transcribed.
/// </summary>
/// <remarks>Answers the file (with range requests, so the page can seek), or 404 NO_AUDIO.</remarks>
public static class RecordingAudio
{
    private static readonly FileExtensionContentTypeProvider Types = new();

    public static IEndpointConventionBuilder MapRecordingAudio(this IEndpointRouteBuilder app) =>
        app.MapGet(RecordingUpload.Route + "/audio", Get).RequireUserKey();

    private static async Task<IResult> Get(string sha256, MeetingCatalog catalog, MeetingPaths paths, CancellationToken ct)
    {
        if (!MeetingPaths.IsSha256(sha256))
            return Results.Json(new { problem = "BAD_HASH" }, statusCode: StatusCodes.Status400BadRequest);
        var meeting = await catalog.FileOfMeeting(sha256, ct).ConfigureAwait(false);
        var path = paths.Intake(sha256);
        // Only a meeting past Announced: until then the file may still be arriving.
        if (meeting is null || string.Equals(meeting.State, nameof(MeetingState.Announced), StringComparison.Ordinal) || !File.Exists(path))
            return Results.Json(new { problem = "NO_AUDIO" }, statusCode: StatusCodes.Status404NotFound);
        var type = Types.TryGetContentType(meeting.FileName, out var t) ? t : "application/octet-stream";
        return Results.File(Path.GetFullPath(path), type, enableRangeProcessing: true);
    }
}
