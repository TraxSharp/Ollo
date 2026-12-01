using Ollo.Audio;
using Ollo.Catalog;
using Ollo.Machines;
using Ollo.Trains.Commands;
using Trax.Effect.Services.EffectJunction;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Notes.Junctions;

/// <summary>Fires Removed on a withdrawn note. Problems: <c>BAD_HASH</c>, <c>NO_NOTE</c>, or the machine's code.</summary>
public class FireRemoved(IMachineInstances instances, MeetingCatalog catalog) : EffectJunction<NoteWithdrawnInput, MeetingAnswer>
{
    public override async Task<MeetingAnswer> Run(NoteWithdrawnInput input)
    {
        if (!MeetingPaths.IsSha256(input.Sha256))
            return MeetingAnswer.Refused("BAD_HASH");
        var note = (await catalog.Notes(CancellationToken).ConfigureAwait(false))
            .FirstOrDefault(n => string.Equals(n.Note.Sha256, input.Sha256, StringComparison.Ordinal));
        if (note is null)
            return MeetingAnswer.Refused("NO_NOTE");
        return await Advance
            .Fire<NoteMachine>(instances, NoteMachine.KeyFor(input.Sha256), nameof(NoteTrigger.Removed), input: null, CancellationToken)
            .ConfigureAwait(false);
    }
}
