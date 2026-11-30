using Ollo.Decisions;
using Trax.Core.Decisions;
using Trax.Core.Junction;

namespace Ollo.Trains.Live.Tag.Junctions;

public class ReadTags : Junction<(YesNoDecision<DecisionSettled>, YesNoDecision<ActionAgreed>, YesNoDecision<QuestionOpen>), LiveTags>
{
    public override Task<LiveTags> Run((YesNoDecision<DecisionSettled>, YesNoDecision<ActionAgreed>, YesNoDecision<QuestionOpen>) input) =>
        Task.FromResult(new LiveTags(input.Item1.Probability, input.Item2.Probability, input.Item3.Probability));
}
