using Ollo.Decisions;
using Ollo.Trains.Live.Questions.Junctions;
using Trax.Core.Functional;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Live.Questions;

/// <summary>
/// Asks the decision model what the newest lines of a live meeting do with a question raised earlier in it. Answered
/// needs <see cref="Answered"/> and Dropped <see cref="Dropped"/>, since either moves the question down the agenda and
/// off "Not discussed yet"; anything less leaves it open. Run by the live agenda each tick for its open questions; not
/// on the schema.
/// </summary>
public class FollowQuestionTrain : ServiceTrain<OpenQuestion, QuestionFollowUp>, IFollowQuestionTrain
{
    public const double Answered = 0.7;
    public const double Dropped = 0.8;

    protected override Task<Either<Exception, QuestionFollowUp>> Junctions() =>
        Decide<OpenQuestion>(q => q.Choice<QuestionFate>())
            .Switch<QuestionFate>(tracks =>
                tracks
                    .When(QuestionFate.Answered, t => t.Chain<ReportFate>(), requireConfidence: Answered)
                    .When(QuestionFate.Dropped, t => t.Chain<ReportFate>(), requireConfidence: Dropped)
                    .When(QuestionFate.StillOpen, t => t.Chain<ReportStillOpen>())
                    .Otherwise(t => t.Chain<ReportStillOpen>())
            )
            .Resolve();
}
