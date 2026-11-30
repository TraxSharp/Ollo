using Ollo.Decisions;
using Ollo.Trains.Checks.FollowUp.Junctions;
using Trax.Core.Functional;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Checks.FollowUp;

/// <summary>
/// Asks the decision model what today's meeting says about an open action item from an earlier one. Done needs 0.75,
/// because it ticks the item in the earlier meeting; anything else 0.5. Below that the item is Unclear and left alone.
/// Run once per open item by the Summarize train's FollowUpItems; not on the schema.
/// </summary>
public class FollowUpItemTrain : ServiceTrain<OpenItem, ItemFollowUp>, IFollowUpItemTrain
{
    protected override Task<Either<Exception, ItemFollowUp>> Junctions() =>
        Decide<OpenItem>(q => q.Choice<ItemStatus>())
            .Switch<ItemStatus>(tracks =>
                tracks
                    .When(ItemStatus.Done, t => t.Chain<ReportStatus>(), requireConfidence: 0.75)
                    .When(ItemStatus.Progressed, t => t.Chain<ReportStatus>())
                    .When(ItemStatus.Blocked, t => t.Chain<ReportStatus>())
                    .When(ItemStatus.NotMentioned, t => t.Chain<ReportStatus>())
                    .RequireConfidence(0.5)
                    .Otherwise(t => t.Chain<ReportUnclear>())
            )
            .Resolve();
}
