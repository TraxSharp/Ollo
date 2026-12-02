using Ollo.Audio;
using Ollo.Catalog;
using Ollo.Cloud;
using Ollo.Machines;
using Ollo.Trains.Commands;
using Trax.Effect.Services.EffectJunction;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Library;

/// <summary>
/// Summarizes a meeting now. On the local model server it claims the link first (one summary on the card at a time);
/// with the opt-in cloud model on, a meeting outside a Keep-local project goes to the cloud model, unclaimed, when no
/// other summary is running.
/// </summary>
public class FireSummarize(IMachineInstances instances, MeetingCatalog catalog, ModelPlace place, CloudStatus cloud) : EffectJunction<SummarizeMeetingInput, MeetingAnswer>
{
    public override async Task<MeetingAnswer> Run(SummarizeMeetingInput input)
    {
        if (!MeetingPaths.IsSha256(input.Sha256))
            return MeetingAnswer.Refused("BAD_HASH");
        if (await catalog.StateOfMeeting(input.Sha256, CancellationToken).ConfigureAwait(false) is not { } meeting)
            return MeetingAnswer.Refused("NO_MEETING");
        if (place.RouteFor(await catalog.MeetingKeepsLocal(input.Sha256, CancellationToken).ConfigureAwait(false)) == ModelRoute.Cloud)
            return await ToCloud(input.Sha256, meeting).ConfigureAwait(false);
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

    private async Task<MeetingAnswer> ToCloud(string sha256, string meeting)
    {
        if (!cloud.Connected)
            return MeetingAnswer.Refused("MODEL_UNAVAILABLE", meeting);
        if ((await catalog.MeetingsIn(MeetingState.Summarizing, CancellationToken).ConfigureAwait(false)).Count > 0)
            return MeetingAnswer.Refused("MODEL_BUSY", meeting);
        return await Advance.Meeting(instances, sha256, MeetingTrigger.Summarize, input: null, CancellationToken).ConfigureAwait(false);
    }
}
