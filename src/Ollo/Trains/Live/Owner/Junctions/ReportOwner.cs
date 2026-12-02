using Ollo.Decisions;
using Trax.Core.Decisions;
using Trax.Core.Junction;

namespace Ollo.Trains.Live.Owner.Junctions;

public class ReportOwner : Junction<ChoiceDecision<ActionOwner>, TaskOwner>
{
    public override Task<TaskOwner> Run(ChoiceDecision<ActionOwner> input) => Task.FromResult(new TaskOwner(input.Choice.ToString(), input.Confidence));
}
