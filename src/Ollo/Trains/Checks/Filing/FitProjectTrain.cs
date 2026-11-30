using Ollo.Decisions;
using Ollo.Trains.Checks.Filing.Junctions;
using Trax.Core.Functional;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Checks.Filing;

/// <summary>
/// Asks the decision model whether a meeting filed under no project belongs in one. Run once per active project by the
/// Summarize train's SuggestFiling; the most likely at 0.6 or more is suggested on the page, never filed on its own.
/// </summary>
public class FitProjectTrain : ServiceTrain<ProjectFit, FitVerdict>, IFitProjectTrain
{
    protected override Task<Either<Exception, FitVerdict>> Junctions() =>
        Decide<ProjectFit>(q => q.YesNo<BelongsTo>())
            .Gate<BelongsTo>(gate => gate.Yes(t => t.Chain<Fits>(), atLeast: 0.6).No(t => t.Chain<DoesNotFit>(), below: 0.6))
            .Resolve();
}
