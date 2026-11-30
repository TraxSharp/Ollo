using Ollo.Audio;
using Ollo.Catalog;
using Ollo.Machines;
using Ollo.Trains.Commands;
using Trax.Effect.Services.EffectJunction;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Library;

public class FireSummarize(IMachineInstances instances, MeetingCatalog catalog) : EffectJunction<SummarizeMeetingInput, MeetingAnswer>
{
    public override async Task<MeetingAnswer> Run(SummarizeMeetingInput input)
    {
        if (!MeetingPaths.IsSha256(input.Sha256))
            return MeetingAnswer.Refused("BAD_HASH");
        if (await catalog.StateOfMeeting(input.Sha256, CancellationToken).ConfigureAwait(false) is not { } meeting)
            return MeetingAnswer.Refused("NO_MEETING");
        var link = await catalog.StateOfModelLink(CancellationToken).ConfigureAwait(false);
        if (string.Equals(link, nameof(ModelLinkState.Busy), StringComparison.Ordinal))
            return MeetingAnswer.Refused("MODEL_BUSY", meeting);
        if (!string.Equals(link, nameof(ModelLinkState.Available), StringComparison.Ordinal))
            return MeetingAnswer.Refused("MODEL_UNAVAILABLE", meeting);

        var claim = await Advance
            .Fire<ModelLinkMachine>(instances, ModelLinkMachine.Key, nameof(ModelLinkTrigger.Claim), input: null, CancellationToken)
            .ConfigureAwait(false);
        if (claim.Problem is not null)
            return MeetingAnswer.Refused("MODEL_BUSY", meeting);
        var answer = await Advance
            .Meeting(instances, input.Sha256, MeetingTrigger.Summarize, input: null, CancellationToken)
            .ConfigureAwait(false);
        if (answer.Problem is not null)
            await Advance
                .Fire<ModelLinkMachine>(instances, ModelLinkMachine.Key, nameof(ModelLinkTrigger.Release), input: null, CancellationToken)
                .ConfigureAwait(false);
        return answer;
    }
}
