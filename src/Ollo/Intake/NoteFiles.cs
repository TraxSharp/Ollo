using Ollo.Audio;
using Ollo.Auth;

namespace Ollo.Intake;

/// <summary>
/// The Mac's sync job, reaching the app over HTTPS (the tailnet) instead of copying files into a container:
/// <list type="bullet">
/// <item><c>GET /sync/state</c>, no key: the notes outbox's version, the last Sync now request's id, and whether
/// auto-sync is on. Nothing in it is private, and it lets an idle run decide without asking 1Password for the key.</item>
/// <item><c>GET /notes/{sha256}</c>, sync key: the note the app offers for that meeting.</item>
/// <item><c>PUT /notes-in/{sha256}</c>, sync key: a note you edited in Obsidian, for <c>noteEdited</c> to read.</item>
/// </list>
/// Each one moves no machine itself: the moves stay pendingNotes, noteFetched, noteEdited and syncProgress.
/// </summary>
public static class NoteFiles
{
    /// <summary>A note is a few hundred kilobytes at most (its transcript); this is far above any.</summary>
    public const long MaxNoteBytes = 8L << 20;

    public static void MapNoteFiles(this IEndpointRouteBuilder app)
    {
        app.MapGet("/sync/state", State).AllowAnonymous();
        app.MapGet("/notes/{sha256}", Note).RequireSyncKey();
        app.MapPut("/notes-in/{sha256}", Edited).RequireSyncKey()
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(MaxNoteBytes));
    }

    private static async Task<IResult> State(MeetingPaths paths, CancellationToken ct) =>
        Results.Json(new
        {
            outbox = await Read(paths.NotesOutbox, ct).ConfigureAwait(false),
            request = await Read(paths.SyncRequest, ct).ConfigureAwait(false),
            autosync = await Read(paths.AutoSyncSetting, ct).ConfigureAwait(false) ?? "on",
        });

    private static IResult Note(string sha256, MeetingPaths paths)
    {
        if (!MeetingPaths.IsSha256(sha256))
            return Results.Json(new { problem = "BAD_HASH" }, statusCode: StatusCodes.Status400BadRequest);
        var path = paths.Note(sha256);
        return File.Exists(path)
            ? Results.File(path, "text/markdown; charset=utf-8")
            : Results.Json(new { problem = "NO_NOTE" }, statusCode: StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> Edited(string sha256, HttpRequest request, MeetingPaths paths, CancellationToken ct)
    {
        if (!MeetingPaths.IsSha256(sha256))
            return Results.Json(new { problem = "BAD_HASH" }, statusCode: StatusCodes.Status400BadRequest);
        var final = paths.NoteEdit(sha256);
        Directory.CreateDirectory(Path.GetDirectoryName(final) ?? ".");
        var part = $"{final}.part-{Guid.NewGuid():N}";
        try
        {
            var file = new FileStream(part, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true);
            await using (file.ConfigureAwait(false))
                await request.Body.CopyToAsync(file, ct).ConfigureAwait(false);
            File.Move(part, final, overwrite: true);
            return Results.NoContent();
        }
        finally
        {
            File.Delete(part);
        }
    }

    private static async Task<string?> Read(string path, CancellationToken ct) =>
        File.Exists(path) ? (await File.ReadAllTextAsync(path, ct).ConfigureAwait(false)).Trim() : null;
}
