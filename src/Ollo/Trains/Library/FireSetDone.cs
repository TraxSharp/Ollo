using Ollo.Audio;
using Ollo.Catalog;
using Ollo.Machines;
using Ollo.Trains.Commands;
using Trax.Effect.Services.EffectJunction;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Library;

public class FireSetDone(IMachineInstances instances, MeetingCatalog catalog) : EffectJunction<SetActionDoneInput, MeetingAnswer>
{
    public override async Task<MeetingAnswer> Run(SetActionDoneInput input)
    {
        if (!MeetingPaths.IsSha256(input.Sha256))
            return MeetingAnswer.Refused("BAD_HASH");
        var task = input.Task.Trim();
        if (task.Length is 0 or > 2000)
            return MeetingAnswer.Refused("BAD_TASK");
        if (await catalog.StateOfMeeting(input.Sha256, CancellationToken).ConfigureAwait(false) is null)
            return MeetingAnswer.Refused("NO_MEETING");
        await Entries.Ensure(instances, input.Sha256, CancellationToken).ConfigureAwait(false);
        var entry = await catalog.EntryOfMeeting(input.Sha256, CancellationToken).ConfigureAwait(false);
        var done = (entry?.Done ?? []).Count(d => !string.Equals(d, task, StringComparison.OrdinalIgnoreCase));
        if (input.Done && done + 1 > EntryLimits.Done)
            return MeetingAnswer.Refused("TOO_MANY_DONE");
        return await Entries
            .Change(instances, input.Sha256, EntryTrigger.TickDone, new TickDoneInput { Task = task, Done = input.Done }, CancellationToken)
            .ConfigureAwait(false);
    }
}
