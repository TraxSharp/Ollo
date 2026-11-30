using Ollo.Decisions;
using Trax.Core.Decisions;
using Trax.Core.Junction;

namespace Ollo.Trains.Checks.Reversal.Junctions;

public class NotReversed : Junction<YesNoDecision<Reverses>, ReversalVerdict>
{
    public override Task<ReversalVerdict> Run(YesNoDecision<Reverses> input) => Task.FromResult(new ReversalVerdict(Reverses: false, input.Probability));
}
