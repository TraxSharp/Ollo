using Ollo.Decisions;
using Trax.Core.Decisions;
using Trax.Core.Junction;

namespace Ollo.Trains.Checks.Filing.Junctions;

public class DoesNotFit : Junction<YesNoDecision<BelongsTo>, FitVerdict>
{
    public override Task<FitVerdict> Run(YesNoDecision<BelongsTo> input) => Task.FromResult(new FitVerdict(Fits: false, input.Probability));
}
