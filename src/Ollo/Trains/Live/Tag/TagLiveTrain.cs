using Ollo.Decisions;
using Ollo.Trains.Live.Tag.Junctions;
using Trax.Core.Functional;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Live.Tag;

/// <summary>
/// Asks the decision model three questions about the newest lines of a live transcript, in one request. Run by
/// <see cref="Ollo.Live.LiveTagger"/> every few seconds of new speech; the page turns the answers into notes at those
/// moments. Not on the schema.
/// </summary>
public class TagLiveTrain : ServiceTrain<LiveWindow, LiveTags>, ITagLiveTrain
{
    protected override Task<Either<Exception, LiveTags>> Junctions() =>
        Decide<LiveWindow>(q => q.YesNo<DecisionSettled>().YesNo<ActionAgreed>().YesNo<QuestionOpen>()).Chain<ReadTags>().Resolve();
}
