using Ollo.Audio;
using Ollo.Auth;
using Ollo.Catalog;
using Ollo.Machines;
using Ollo.Trains.Commands;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.EffectJunction;
using Trax.Effect.Services.ServiceTrain;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Library;

public class FireArchive(IMachineInstances instances, MeetingCatalog catalog)
    : EffectJunction<ArchiveMeetingInput, MeetingAnswer>
{
    public override async Task<MeetingAnswer> Run(ArchiveMeetingInput input)
    {
        if (!MeetingPaths.IsSha256(input.Sha256))
            return MeetingAnswer.Refused("BAD_HASH");
        if (await catalog.StateOfMeeting(input.Sha256, CancellationToken).ConfigureAwait(false) is null)
            return MeetingAnswer.Refused("NO_MEETING");
        await Entries.Ensure(instances, input.Sha256, CancellationToken).ConfigureAwait(false);
        return await Advance
            .Fire<EntryMachine>(
                instances,
                EntryMachine.KeyFor(input.Sha256),
                input.Archived ? nameof(EntryTrigger.Archive) : nameof(EntryTrigger.Restore),
                input: null,
                CancellationToken
            )
            .ConfigureAwait(false);
    }
}
