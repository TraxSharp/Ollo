using Ollo.Audio;
using Ollo.Machines;
using Trax.Effect.Services.EffectJunction;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Commands.Discard.Junctions;

/// <summary>Fires Discard; once the meeting is Discarded, its recording (if still there) and work folder are deleted.</summary>
public class FireDiscard(IMachineInstances instances, MeetingPaths paths) : EffectJunction<DiscardMeetingInput, MeetingAnswer>
{
    public override async Task<MeetingAnswer> Run(DiscardMeetingInput input)
    {
        if (!MeetingPaths.IsSha256(input.Sha256))
            return MeetingAnswer.Refused("BAD_HASH");
        var answer = await Advance
            .Meeting(instances, input.Sha256, MeetingTrigger.Discard, input: null, CancellationToken)
            .ConfigureAwait(false);
        if (answer.Problem is null && string.Equals(answer.State, "Discarded", StringComparison.Ordinal))
        {
            File.Delete(paths.Intake(input.Sha256));
            var work = paths.WorkDir(input.Sha256);
            if (Directory.Exists(work))
                Directory.Delete(work, recursive: true);
        }
        return answer;
    }
}
