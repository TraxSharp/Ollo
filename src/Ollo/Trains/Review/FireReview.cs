using Ollo.Audio;
using Ollo.Catalog;
using Ollo.Machines;
using Ollo.Summaries;
using Ollo.Trains.Commands;
using Ollo.Trains.Library;
using Trax.Effect.Services.EffectJunction;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Review;

public class FireReview(IMachineInstances instances, MeetingCatalog catalog) : EffectJunction<ReviewItemInput, MeetingAnswer>
{
    public override async Task<MeetingAnswer> Run(ReviewItemInput input)
    {
        if (!MeetingPaths.IsSha256(input.Sha256))
            return MeetingAnswer.Refused("BAD_HASH");
        if (!Reviewing.IsKind(input.Kind))
            return MeetingAnswer.Refused("BAD_KIND");
        var text = input.Text.Trim();
        if (text.Length is 0 or > EntryLimits.Mark)
            return MeetingAnswer.Refused("BAD_TEXT");
        if (await catalog.StateOfMeeting(input.Sha256, CancellationToken).ConfigureAwait(false) is null)
            return MeetingAnswer.Refused("NO_MEETING");
        await Entries.Ensure(instances, input.Sha256, CancellationToken).ConfigureAwait(false);
        var entry = await catalog.EntryOfMeeting(input.Sha256, CancellationToken).ConfigureAwait(false);
        var others = (entry?.Reviewed ?? []).Count(r => !(string.Equals(r.Kind, input.Kind, StringComparison.Ordinal) && Reviewing.Same(r.Text, text)));
        if (input.Keep is not null && others + 1 > EntryLimits.Reviewed)
            return MeetingAnswer.Refused("TOO_MANY_REVIEWED");
        return await Entries
            .Change(instances, input.Sha256, EntryTrigger.SetReviewed, new SetReviewedInput { Kind = input.Kind, Text = text, Keep = input.Keep }, CancellationToken)
            .ConfigureAwait(false);
    }
}
