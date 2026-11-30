using Ollo.Decisions;
using Ollo.Trains.Checks.Reversal.Junctions;
using Trax.Core.Functional;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Checks.Reversal;

/// <summary>
/// Asks the decision model whether today's decision reverses an earlier one of the same project. Only 0.7 and up is
/// called a reversal, since the note then says so. Run per candidate pair by the Summarize train's FindReversals.
/// </summary>
public class CompareDecisionsTrain : ServiceTrain<DecisionPair, ReversalVerdict>, ICompareDecisionsTrain
{
    protected override Task<Either<Exception, ReversalVerdict>> Junctions() =>
        Decide<DecisionPair>(q => q.YesNo<Reverses>())
            .Gate<Reverses>(gate => gate.Yes(t => t.Chain<Reversed>(), atLeast: 0.7).No(t => t.Chain<NotReversed>(), below: 0.7))
            .Resolve();
}
