using Ollo.Decisions;
using Trax.Core.Decisions;
using Trax.Core.Junction;

namespace Ollo.Trains.Live.Sections.Junctions;

public class Matched : Junction<YesNoDecision<SaysForSection>, SectionMatch>
{
    public override Task<SectionMatch> Run(YesNoDecision<SaysForSection> input) => Task.FromResult(new SectionMatch(Matches: true, input.Probability));
}
