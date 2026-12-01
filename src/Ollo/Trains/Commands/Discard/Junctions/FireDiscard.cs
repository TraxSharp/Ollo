using System.Globalization;
using Ollo.Audio;
using Ollo.Catalog;
using Ollo.Machines;
using Trax.Effect.Services.EffectJunction;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Commands.Discard.Junctions;

/// <summary>
/// Fires Discard; once the meeting is Discarded, everything made from it is deleted: its recording (if still there),
/// work folder, transcript, summary, search index, and Obsidian note (offered, or sent in from the vault). A note the
/// Mac was offered is withdrawn, so the sync job deletes the vault's copy too.
/// </summary>
public class FireDiscard(IMachineInstances instances, MeetingCatalog catalog, MeetingPaths paths, TimeProvider clock)
    : EffectJunction<DiscardMeetingInput, MeetingAnswer>
{
    public override async Task<MeetingAnswer> Run(DiscardMeetingInput input)
    {
        if (!MeetingPaths.IsSha256(input.Sha256))
            return MeetingAnswer.Refused("BAD_HASH");
        var answer = await Advance
            .Meeting(instances, input.Sha256, MeetingTrigger.Discard, input: null, CancellationToken)
            .ConfigureAwait(false);
        if (answer.Problem is null && string.Equals(answer.State, nameof(MeetingState.Discarded), StringComparison.Ordinal))
        {
            DeleteFiles(input.Sha256);
            await Withdraw(input.Sha256).ConfigureAwait(false);
        }
        return answer;
    }

    private void DeleteFiles(string sha)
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

    /// <summary>Withdraws the meeting's note, if it has one in the vault (or on its way), and tells the sync job.</summary>
    private async Task Withdraw(string sha)
    {
        var note = (await catalog.Notes(CancellationToken).ConfigureAwait(false))
            .FirstOrDefault(n => string.Equals(n.Note.Sha256, sha, StringComparison.Ordinal));
        if (note is null || note.State is not (nameof(NoteState.Offered) or nameof(NoteState.Delivered)))
            return;
        var withdrawn = await Advance
            .Fire<NoteMachine>(instances, NoteMachine.KeyFor(sha), nameof(NoteTrigger.Withdraw), input: null, CancellationToken)
            .ConfigureAwait(false);
        if (withdrawn.Problem is not null)
            return;
        Directory.CreateDirectory(Path.GetDirectoryName(paths.NotesOutbox) ?? ".");
        await File
            .WriteAllTextAsync(paths.NotesOutbox, clock.GetUtcNow().Ticks.ToString(CultureInfo.InvariantCulture), CancellationToken)
            .ConfigureAwait(false);
    }
}
