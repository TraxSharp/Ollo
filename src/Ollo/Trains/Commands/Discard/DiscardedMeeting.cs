using System.Globalization;
using Ollo.Audio;
using Ollo.Catalog;
using Ollo.Machines;
using Ollo.Trains.Notes;
using Trax.StateMachine;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Commands.Discard;

/// <summary>
/// What is left of a discarded meeting: nothing made from it. Its recording (if still there), work folder, transcript,
/// summary, search index and Obsidian note (offered, or sent in from the vault) are deleted, and a note the Mac was
/// offered or has is withdrawn, so the sync job deletes the vault's copy too. The discard does this, and each export
/// does it again for every discarded meeting (<see cref="Notes.Junctions.TidyNotes"/>), so whatever one run missed is
/// still done.
/// </summary>
internal static class DiscardedMeeting
{
    /// <summary>Withdraw meets a fetch of the same note now and then (<c>CONFLICT</c>); it is fired again at once.</summary>
    private const int ConflictAttempts = 10;

    /// <summary>
    /// Deletes the meeting's files and, unless told it has no note to withdraw (<paramref name="withdraw"/> false),
    /// withdraws its note; true when a note was withdrawn.
    /// </summary>
    public static Task<bool> Clear(
        IMachineInstances instances,
        MeetingCatalog catalog,
        MeetingPaths paths,
        TimeProvider clock,
        string sha,
        bool withdraw,
        CancellationToken ct
    ) =>
        NoteGate.Run(
            async () =>
            {
                DeleteFiles(paths, sha);
                if (!withdraw || !await Withdraw(instances, catalog, sha, ct).ConfigureAwait(false))
                    return false;
                Directory.CreateDirectory(Path.GetDirectoryName(paths.NotesOutbox) ?? ".");
                await File
                    .WriteAllTextAsync(paths.NotesOutbox, clock.GetUtcNow().Ticks.ToString(CultureInfo.InvariantCulture), ct)
                    .ConfigureAwait(false);
                return true;
            },
            ct
        );

    private static void DeleteFiles(MeetingPaths paths, string sha)
    {
        string[] files =
        [
            paths.Intake(sha),
            paths.Transcript(sha),
            paths.TranscriptJson(sha),
            paths.Summary(sha),
            paths.SummaryMarkdown(sha),
            paths.Index(sha),
            paths.Note(sha),
            paths.NoteEdit(sha),
        ];
        // File.Delete passes over a missing file, but not a missing folder (no summaries yet, say).
        foreach (var file in files.Where(File.Exists))
            File.Delete(file);
        var work = paths.WorkDir(sha);
        if (Directory.Exists(work))
            Directory.Delete(work, recursive: true);
    }

    /// <summary>Withdraws the meeting's note if it is in the vault or on its way there; true when it was.</summary>
    private static async Task<bool> Withdraw(IMachineInstances instances, MeetingCatalog catalog, string sha, CancellationToken ct)
    {
        var conflict = RefusalCode.Conflict.ToWire();
        for (var attempt = 1; attempt <= ConflictAttempts; attempt++)
        {
            if (await catalog.StateOfNote(sha, ct).ConfigureAwait(false) is not (nameof(NoteState.Offered) or nameof(NoteState.Delivered)))
                return false;
            var answer = await Advance
                .Fire<NoteMachine>(instances, NoteMachine.KeyFor(sha), nameof(NoteTrigger.Withdraw), input: null, ct)
                .ConfigureAwait(false);
            if (answer.Problem is null)
                return true;
            if (!string.Equals(answer.Problem, conflict, StringComparison.Ordinal))
                return false;
        }
        return false;
    }
}
