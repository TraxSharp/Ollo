using Ollo.Decisions;
using Trax.Core.Decisions;
using Trax.Core.Junction;

namespace Ollo.Trains.Live.Recall.Junctions;

public class Refers : Junction<YesNoDecision<RefersToEarlier>, RecallSpotted>
{
    public override Task<RecallSpotted> Run(YesNoDecision<RefersToEarlier> input) => Task.FromResult(new RecallSpotted(Refers: true, input.Probability));
}
