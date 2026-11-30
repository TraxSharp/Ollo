using Ollo.Decisions;
using Trax.Core.Decisions;
using Trax.Core.Junction;

namespace Ollo.Trains.Checks.FollowUp.Junctions;

public class ReportUnclear : Junction<ChoiceDecision<ItemStatus>, ItemFollowUp>
{
    public override Task<ItemFollowUp> Run(ChoiceDecision<ItemStatus> input) => Task.FromResult(new ItemFollowUp("Unclear", input.Confidence));
}
