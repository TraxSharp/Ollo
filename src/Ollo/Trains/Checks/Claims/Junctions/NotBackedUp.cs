using Ollo.Decisions;
using Trax.Core.Decisions;
using Trax.Core.Junction;

namespace Ollo.Trains.Checks.Claims.Junctions;

public class NotBackedUp : Junction<YesNoDecision<Supported>, ClaimVerdict>
{
    public override Task<ClaimVerdict> Run(YesNoDecision<Supported> input) => Task.FromResult(new ClaimVerdict(Maybe: true, input.Probability));
}
