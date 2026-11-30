using Ollo.Audio;
using Ollo.Machines;
using Trax.Effect.Services.EffectJunction;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Commands.Retry.Junctions;

public class FireRetry(IMachineInstances instances) : EffectJunction<RetryMeetingInput, MeetingAnswer>
{
    public override async Task<MeetingAnswer> Run(RetryMeetingInput input) =>
        MeetingPaths.IsSha256(input.Sha256)
            ? await Advance
                .Meeting(instances, input.Sha256, MeetingTrigger.Retry, input: null, CancellationToken)
                .ConfigureAwait(false)
            : MeetingAnswer.Refused("BAD_HASH");
}
