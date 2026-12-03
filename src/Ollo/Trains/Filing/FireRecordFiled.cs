using Ollo.Audio;
using Ollo.Catalog;
using Ollo.Machines;
using Ollo.Trains.Commands;
using Ollo.Trains.Library;
using Trax.Effect.Services.EffectJunction;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Filing;

/// <summary>Fires RecordFiled on the meeting's entry. Problems: <c>BAD_HASH</c>, <c>NO_MEETING</c>, <c>TOO_MANY_FILED</c>.</summary>
public class FireRecordFiled(IMachineInstances instances, MeetingCatalog catalog) : EffectJunction<RecordFiledCommand, MeetingAnswer>
{
    public override async Task<MeetingAnswer> Run(RecordFiledCommand input)
    {
        if (!MeetingPaths.IsSha256(input.Sha256))
            return MeetingAnswer.Refused("BAD_HASH");
        if (await catalog.StateOfMeeting(input.Sha256, CancellationToken).ConfigureAwait(false) is null)
            return MeetingAnswer.Refused("NO_MEETING");
        await Entries.Ensure(instances, input.Sha256, CancellationToken).ConfigureAwait(false);
        if (((await catalog.EntryOfMeeting(input.Sha256, CancellationToken).ConfigureAwait(false))?.Filed?.Length ?? 0) >= EntryLimits.Filed)
            return MeetingAnswer.Refused("TOO_MANY_FILED");
        return await Entries.Change(instances, input.Sha256, EntryTrigger.RecordFiled, new RecordFiledInput { Filed = input.Filed }, CancellationToken).ConfigureAwait(false);
    }
}
