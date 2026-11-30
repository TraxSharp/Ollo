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
        var done = (entry?.Done ?? []).Where(d => !string.Equals(d, task, StringComparison.OrdinalIgnoreCase)).ToList();
        if (input.Done)
            done.Add(task);
        if (done.Count > EntryLimits.Done)
            return MeetingAnswer.Refused("TOO_MANY_DONE");
        return await Advance
            .Fire<EntryMachine>(
                instances,
                EntryMachine.KeyFor(input.Sha256),
                nameof(EntryTrigger.SetDone),
                Advance.Input(new SetDoneInput { Done = [.. done] }),
                CancellationToken
            )
            .ConfigureAwait(false);
    }
}
