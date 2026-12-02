using Ollo.Decisions;
using Ollo.Trains.Live.Sections.Junctions;
using Trax.Core.Functional;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Live.Sections;

/// <summary>
/// Asks the decision model whether a live meeting's newest lines say something for one section of its type (a
/// Standup's Blockers, a customer call's Objections). At <see cref="Bar"/> the lines collect under the section on the
/// live agenda. Run once per section each tick, for a meeting whose type has sections; not on the schema.
/// </summary>
public class MatchSectionTrain : ServiceTrain<SectionWindow, SectionMatch>, IMatchSectionTrain
{
    public const double Bar = 0.7;

    protected override Task<Either<Exception, SectionMatch>> Junctions() =>
        Decide<SectionWindow>(q => q.YesNo<SaysForSection>())
            .Gate<SaysForSection>(gate => gate.Yes(t => t.Chain<Matched>(), atLeast: Bar).No(t => t.Chain<NotMatched>(), below: Bar))
            .Resolve();
}
