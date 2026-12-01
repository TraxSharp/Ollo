using Ollo.Audio;
using Ollo.Machines;
using Trax.Effect.Services.EffectJunction;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Commands.Retry.Junctions;

/// <summary>Transcribes the meeting again; without the speech tools, it waits for them instead of failing again.</summary>
public class FireRetry(IMachineInstances instances, SpeechTools tools) : EffectJunction<RetryMeetingInput, MeetingAnswer>
{
    public override async Task<MeetingAnswer> Run(RetryMeetingInput input) =>
        MeetingPaths.IsSha256(input.Sha256)
            ? await Advance
                .Meeting(instances, input.Sha256, tools.Ready ? MeetingTrigger.Retry : MeetingTrigger.WaitForTools, input: null, CancellationToken)
                .ConfigureAwait(false)
            : MeetingAnswer.Refused("BAD_HASH");
}
