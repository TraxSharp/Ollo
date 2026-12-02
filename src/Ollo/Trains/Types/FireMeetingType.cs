using Ollo.Audio;
using Ollo.Catalog;
using Ollo.Machines;
using Ollo.Summaries;
using Ollo.Trains.Commands;
using Ollo.Trains.Library;
using Trax.Effect.Services.EffectJunction;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Types;

/// <summary>
/// Checks the meeting and the type exist, makes sure the meeting has an entry, and fires SetType on it. Problems:
/// <c>BAD_HASH</c>, <c>NO_MEETING</c>, <c>NO_TYPE</c>.
/// </summary>
public class FireMeetingType(IMachineInstances instances, MeetingCatalog catalog) : EffectJunction<SetMeetingTypeCommand, MeetingAnswer>
{
    public override async Task<MeetingAnswer> Run(SetMeetingTypeCommand input)
    {
        if (!MeetingPaths.IsSha256(input.Sha256))
            return MeetingAnswer.Refused("BAD_HASH");
        if (await catalog.StateOfMeeting(input.Sha256, CancellationToken).ConfigureAwait(false) is null)
            return MeetingAnswer.Refused("NO_MEETING");
        var type = Edits.Tidy(input.Type);
        if (type is not null && MeetingTypes.Find(type, await catalog.MeetingTypes(CancellationToken).ConfigureAwait(false)) is null)
            return MeetingAnswer.Refused("NO_TYPE");

        await Entries.Ensure(instances, input.Sha256, CancellationToken).ConfigureAwait(false);
        return await Advance
            .Fire<EntryMachine>(
                instances,
                EntryMachine.KeyFor(input.Sha256),
                nameof(EntryTrigger.SetType),
                Advance.Input(new SetTypeInput { Type = type }),
                CancellationToken
            )
            .ConfigureAwait(false);
    }
}
