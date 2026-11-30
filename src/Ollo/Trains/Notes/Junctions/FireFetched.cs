using Ollo.Audio;
using Ollo.Catalog;
using Ollo.Machines;
using Ollo.Trains.Commands;
using Trax.Effect.Services.EffectJunction;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Notes.Junctions;

public class FireFetched(IMachineInstances instances, MeetingCatalog catalog) : EffectJunction<NoteFetchedInput, MeetingAnswer>
{
    public override async Task<MeetingAnswer> Run(NoteFetchedInput input)
    {
        if (!MeetingPaths.IsSha256(input.Sha256))
            return MeetingAnswer.Refused("BAD_HASH");
        var note = (await catalog.Notes(CancellationToken).ConfigureAwait(false))
            .FirstOrDefault(n => string.Equals(n.Note.Sha256, input.Sha256, StringComparison.Ordinal));
        if (note is null)
            return MeetingAnswer.Refused("NO_NOTE");
        if (note.Note.Version != input.Version)
            return MeetingAnswer.Refused("STALE", note.State);
        return await Advance
            .Fire<NoteMachine>(instances, NoteMachine.KeyFor(input.Sha256), nameof(NoteTrigger.Fetched), input: null, CancellationToken)
            .ConfigureAwait(false);
    }
}
