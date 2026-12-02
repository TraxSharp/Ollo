using Ollo.Decisions;
using Trax.Core.Decisions;
using Trax.Core.Junction;

namespace Ollo.Trains.Live.Questions.Junctions;

/// <summary>Still open, or not sure enough to say otherwise: the question stays where it is.</summary>
public class ReportStillOpen : Junction<ChoiceDecision<QuestionFate>, QuestionFollowUp>
{
    public override Task<QuestionFollowUp> Run(ChoiceDecision<QuestionFate> input) =>
        Task.FromResult(new QuestionFollowUp(nameof(QuestionFate.StillOpen), input.Confidence));
}
