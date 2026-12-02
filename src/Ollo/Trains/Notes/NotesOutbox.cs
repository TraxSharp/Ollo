using System.Security.Cryptography;
using Ollo.Audio;

namespace Ollo.Trains.Notes;

/// <summary>
/// The notes outbox's version, which <c>GET /sync/state</c> answers without a key: a new random token each time a note
/// is offered or withdrawn. The Mac's sync job only compares it with the last one it saw, so it can tell there is work
/// without reading its key; nobody who reads it can tell when notes changed.
/// </summary>
internal static class NotesOutbox
{
    public static async Task Bump(MeetingPaths paths, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(paths.NotesOutbox) ?? ".");
        var token = System.Buffers.Text.Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(16));
        await File.WriteAllTextAsync(paths.NotesOutbox, token, ct).ConfigureAwait(false);
    }
}
