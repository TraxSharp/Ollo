using Trax.Core.Decisions;
using Trax.Core.Junction;

namespace Ollo.Trains.Checks.Misheard.Junctions;

public class Likely : Junction<YesNoDecision<Decisions.Misheard>, MisheardVerdict>
{
    public override Task<MisheardVerdict> Run(YesNoDecision<Decisions.Misheard> input) => Task.FromResult(new MisheardVerdict(Keep: true, input.Probability));
}
