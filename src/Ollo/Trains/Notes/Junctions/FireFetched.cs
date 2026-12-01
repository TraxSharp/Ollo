using Ollo.Audio;
using Ollo.Catalog;
using Ollo.Machines;
using Ollo.Trains.Commands;
using Trax.Effect.Services.EffectJunction;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Notes.Junctions;

/// <summary>
/// Fires Fetched for the version the Mac copied, then deletes the app's copy of it: the vault has it now, and a note
/// (its summary and transcript) stays readable with the sync key only while it is on its way. A newer version written
/// since is kept for the next fetch. Done behind the <see cref="NoteGate"/>, so the export cannot offer a newer version
/// between the check and the delete.
/// </summary>
public class FireFetched(IMachineInstances instances, MeetingCatalog catalog, MeetingPaths paths, AudioHasher hasher)
    : EffectJunction<NoteFetchedInput, MeetingAnswer>
{
    public override Task<MeetingAnswer> Run(NoteFetchedInput input) =>
        MeetingPaths.IsSha256(input.Sha256)
            ? NoteGate.Run(() => Fetched(input), CancellationToken)
            : Task.FromResult(MeetingAnswer.Refused("BAD_HASH"));

    private async Task<MeetingAnswer> Fetched(NoteFetchedInput input)
    {
        var note = (await catalog.Notes(CancellationToken).ConfigureAwait(false))
            .FirstOrDefault(n => string.Equals(n.Note.Sha256, input.Sha256, StringComparison.Ordinal));
        if (note is null)
            return MeetingAnswer.Refused("NO_NOTE");
        if (note.Note.Version != input.Version)
            return MeetingAnswer.Refused("STALE", note.State);
        var answer = await Advance
            .Fire<NoteMachine>(instances, NoteMachine.KeyFor(input.Sha256), nameof(NoteTrigger.Fetched), input: null, CancellationToken)
            .ConfigureAwait(false);
        if (answer.Problem is null)
        {
            var path = paths.Note(input.Sha256);
            if (string.Equals(await hasher.HashIfPresent(path, CancellationToken).ConfigureAwait(false), note.Note.Hash, StringComparison.Ordinal))
                File.Delete(path);
        }
        return answer;
    }
}
