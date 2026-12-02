using Ollo.Decisions;
using Ollo.Trains.Live.Recall.Junctions;
using Ollo.Trains.Live.Tag;
using Trax.Core.Functional;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Live.Recall;

/// <summary>
/// Asks the decision model whether a live meeting's newest lines refer to an earlier meeting, decision or commitment.
/// At <see cref="Bar"/> the live agenda searches the project's earlier meetings and shows the best match as a card.
/// It reads the same window as <see cref="TagLiveTrain"/>, so its question goes in the same request. Not on the schema.
/// </summary>
public class SpotRecallTrain : ServiceTrain<LiveWindow, RecallSpotted>, ISpotRecallTrain
{
    public const double Bar = 0.7;

    protected override Task<Either<Exception, RecallSpotted>> Junctions() =>
        Decide<LiveWindow>(q => q.YesNo<RefersToEarlier>())
            .Gate<RefersToEarlier>(gate => gate.Yes(t => t.Chain<Refers>(), atLeast: Bar).No(t => t.Chain<DoesNotRefer>(), below: Bar))
            .Resolve();
}
