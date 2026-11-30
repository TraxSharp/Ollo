using Ollo.Trains.Checks.Misheard.Junctions;
using Trax.Core.Functional;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Checks.Misheard;

/// <summary>
/// Asks the decision model whether a correction the summarizer proposed fits the line it came from. At 0.6 and up it
/// is offered on the page as a rule to add. Run per proposal by the Summarize train's CheckSuggestions.
/// </summary>
public class CheckMisheardTrain : ServiceTrain<HeardWords, MisheardVerdict>, ICheckMisheardTrain
{
    protected override Task<Either<Exception, MisheardVerdict>> Junctions() =>
        Decide<HeardWords>(q => q.YesNo<Decisions.Misheard>())
            .Gate<Decisions.Misheard>(gate => gate.Yes(t => t.Chain<Likely>(), atLeast: 0.6).No(t => t.Chain<Unlikely>(), below: 0.6))
            .Resolve();
}
