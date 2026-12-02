using Ollo.Decisions;
using Ollo.Trains.Live.Owner.Junctions;
using Trax.Core.Functional;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Live.Owner;

/// <summary>
/// Asks the decision model who took on a task the live tagger found: you (the microphone side), someone on the call,
/// or unclear. You needs <see cref="You"/>, since the agenda then says "You took on"; someone else
/// <see cref="SomeoneElse"/>; anything less is Unclear. Run once per action item the live agenda finds; not on the
/// schema.
/// </summary>
public class FindOwnerTrain : ServiceTrain<TakenOn, TaskOwner>, IFindOwnerTrain
{
    public const double You = 0.7;
    public const double SomeoneElse = 0.6;

    protected override Task<Either<Exception, TaskOwner>> Junctions() =>
        Decide<TakenOn>(q => q.Choice<ActionOwner>())
            .Switch<ActionOwner>(tracks =>
                tracks
                    .When(ActionOwner.You, t => t.Chain<ReportOwner>(), requireConfidence: You)
                    .When(ActionOwner.SomeoneElse, t => t.Chain<ReportOwner>(), requireConfidence: SomeoneElse)
                    .When(ActionOwner.Unclear, t => t.Chain<ReportUnclearOwner>())
                    .Otherwise(t => t.Chain<ReportUnclearOwner>())
            )
            .Resolve();
}
