using Ollo.Decisions;
using Ollo.Trains.Checks.Claims.Junctions;
using Trax.Core.Functional;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Checks.Claims;

/// <summary>
/// Asks the decision model whether one decision or action item is backed up by the turns the summarizer cited for it.
/// Below 0.6 it is kept as "maybe": shown apart, never dropped, since the model can miss a paraphrase. Run once per
/// item by the Summarize train's CheckNotes; not on the schema.
/// </summary>
public class CheckClaimTrain : ServiceTrain<Claim, ClaimVerdict>, ICheckClaimTrain
{
    protected override Task<Either<Exception, ClaimVerdict>> Junctions() =>
        Decide<Claim>(q => q.YesNo<Supported>())
            .Gate<Supported>(gate => gate.Yes(t => t.Chain<BackedUp>(), atLeast: 0.6).No(t => t.Chain<NotBackedUp>(), below: 0.6))
            .Resolve();
}
