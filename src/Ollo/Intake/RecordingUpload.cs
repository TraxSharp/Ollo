using System.Security.Cryptography;
using Ollo.Audio;
using Ollo.Auth;
using Ollo.Catalog;
using Ollo.Machines;
using Microsoft.AspNetCore.Mvc;

namespace Ollo.Intake;

/// <summary>
/// <c>PUT /recordings/{sha256}</c>: a recording, uploaded into <c>intake/&lt;sha256&gt;</c>, by the page (user key) or by the
/// Mac's sync job for a file dropped in the inbox (sync key). The page's
/// equivalent of the sync job's upload, and no more: it takes a file only for a meeting the user's key
/// started that is still <c>Announced</c>, of exactly the announced size, whose bytes hash to the name. Moving the
/// meeting on is still the machine's move (<c>recordingUploaded</c>), which hashes the file again.
/// </summary>
/// <remarks>
/// Not GraphQL, since the body is the audio. Answers 204, or a JSON <c>{ "problem": "..." }</c>: 400 BAD_HASH or
/// BAD_SIZE, 404 NO_MEETING, 409 NOT_ANNOUNCED (with the state), 422 HASH_MISMATCH.
/// </remarks>
public static class RecordingUpload
{
    public const string Route = "/recordings/{sha256}";

    /// <summary>About eight hours at the page's 128 kbit/s.</summary>
    public const long MaxBytes = 1L << 30;

    public static IEndpointConventionBuilder MapRecordingUpload(this IEndpointRouteBuilder app) =>
        app.MapPut(Route, Put)
            .RequireUserOrSyncKey()
            .WithMetadata(new RequestSizeLimitAttribute(MaxBytes));

    private static async Task<IResult> Put(
        string sha256,
        HttpRequest request,
        MeetingCatalog catalog,
        MeetingPaths paths,
        CancellationToken ct
    )
    {
        if (!MeetingPaths.IsSha256(sha256))
            return Problem(StatusCodes.Status400BadRequest, "BAD_HASH");
        var meeting = await catalog.FileOfMeeting(sha256, ct).ConfigureAwait(false);
        if (meeting is null)
            return Problem(StatusCodes.Status404NotFound, "NO_MEETING");
        if (!string.Equals(meeting.State, nameof(MeetingState.Announced), StringComparison.Ordinal))
            return Problem(StatusCodes.Status409Conflict, "NOT_ANNOUNCED", meeting.State);
        if (request.ContentLength != meeting.SizeBytes)
            return Problem(StatusCodes.Status400BadRequest, "BAD_SIZE");

        // Written beside the final name and moved into place only once its hash matches, so intake/<sha256> is only
        // ever the whole, right file.
        var final = paths.Intake(sha256);
        var part = $"{final}.part-{Guid.NewGuid():N}";
        try
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long written = 0;
            var file = new FileStream(part, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 20, useAsync: true);
            await using (file.ConfigureAwait(false))
            {
                var buffer = new byte[1 << 16];
                int read;
                while ((read = await request.Body.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    written += read;
                    if (written > meeting.SizeBytes)
                        return Problem(StatusCodes.Status400BadRequest, "BAD_SIZE");
                    hash.AppendData(buffer, 0, read);
                    await file.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                }
            }
            if (written != meeting.SizeBytes)
                return Problem(StatusCodes.Status400BadRequest, "BAD_SIZE");
            if (!string.Equals(Convert.ToHexStringLower(hash.GetHashAndReset()), sha256, StringComparison.Ordinal))
                return Problem(StatusCodes.Status422UnprocessableEntity, "HASH_MISMATCH");
            File.Move(part, final, overwrite: true);
            return Results.NoContent();
        }
        finally
        {
            File.Delete(part);
        }
    }

    private static IResult Problem(int status, string problem, string? state = null) =>
        Results.Json(new { problem, state }, statusCode: status);
}
