using Ollo.Decisions;
using Trax.Core.Decisions;
using Trax.Core.Junction;

namespace Ollo.Trains.Live.Questions.Junctions;

public class ReportFate : Junction<ChoiceDecision<QuestionFate>, QuestionFollowUp>
{
    public override Task<QuestionFollowUp> Run(ChoiceDecision<QuestionFate> input) =>
        Task.FromResult(new QuestionFollowUp(input.Choice.ToString(), input.Confidence));
}
