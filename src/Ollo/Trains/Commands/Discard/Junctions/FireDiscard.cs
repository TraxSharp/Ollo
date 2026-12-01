using Ollo.Audio;
using Ollo.Catalog;
using Ollo.Machines;
using Trax.Effect.Services.EffectJunction;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Commands.Discard.Junctions;

/// <summary>
/// Fires Discard; once the meeting is Discarded, everything made from it is deleted and its note withdrawn
/// (<see cref="DiscardedMeeting"/>).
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
            await DiscardedMeeting.Clear(instances, catalog, paths, clock, input.Sha256, withdraw: true, CancellationToken).ConfigureAwait(false);
        return answer;
    }
}
