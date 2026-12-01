using Ollo.Audio;
using Ollo.Catalog;
using Ollo.Machines;
using Ollo.Trains.Commands.Discard;
using Trax.Effect.Services.EffectJunction;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Notes.Junctions;

/// <summary>
/// Before each export, keeps the notes folder to what is still on its way to the vault. Every discarded meeting's
/// files are deleted and its note withdrawn (<see cref="DiscardedMeeting"/>): one a discard missed, or one discarded
/// before discards did this, is done now. A delivered note's file is deleted when it is the version the vault has,
/// as a fetch does; one kept from before fetches did that is deleted now.
/// </summary>
public class TidyNotes(IMachineInstances instances, MeetingCatalog catalog, MeetingPaths paths, AudioHasher hasher, TimeProvider clock)
    : EffectJunction<ExportNotesInput, ExportNotesInput>
{
    public override async Task<ExportNotesInput> Run(ExportNotesInput input)
    {
        var discarded = (await catalog.MeetingsIn(MeetingState.Discarded, CancellationToken).ConfigureAwait(false)).ToHashSet(StringComparer.Ordinal);
        var notes = await catalog.Notes(CancellationToken).ConfigureAwait(false);
        var withdrawable = notes
            .Where(n => n.State is nameof(NoteState.Offered) or nameof(NoteState.Delivered))
            .Select(n => n.Note.Sha256)
            .ToHashSet(StringComparer.Ordinal);
        foreach (var sha in discarded)
            await DiscardedMeeting.Clear(instances, catalog, paths, clock, sha, withdrawable.Contains(sha), CancellationToken).ConfigureAwait(false);

        var delivered = notes
            .Where(n =>
                string.Equals(n.State, nameof(NoteState.Delivered), StringComparison.Ordinal)
                && !discarded.Contains(n.Note.Sha256)
                && File.Exists(paths.Note(n.Note.Sha256))
            );
        foreach (var note in delivered)
            await NoteGate.Run(() => DeleteIfDelivered(note.Note.Sha256), CancellationToken).ConfigureAwait(false);
        return input;
    }

    /// <summary>Deletes the note's file if it is the version the vault has (read again: a newer one may be offered by now).</summary>
    private async Task<bool> DeleteIfDelivered(string sha)
    {
        var path = paths.Note(sha);
        var hash = await hasher.HashIfPresent(path, CancellationToken).ConfigureAwait(false);
        var note = (await catalog.Notes(CancellationToken).ConfigureAwait(false)).FirstOrDefault(n => string.Equals(n.Note.Sha256, sha, StringComparison.Ordinal));
        if (hash is null || note is null || !string.Equals(note.State, nameof(NoteState.Delivered), StringComparison.Ordinal) || !string.Equals(note.Note.Hash, hash, StringComparison.Ordinal))
            return false;
        File.Delete(path);
        return true;
    }
}
