using Ollo.Auth;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Library;

/// <summary>A meeting's summary, read from the JSON the Summarize train wrote.</summary>
[TraxAuthorize(Roles = OlloRoles.User)]
[TraxQuery(Namespace = "meetings", Description = "A meeting's summary, decisions and action items")]
public class SummaryTrain : ServiceTrain<SummaryInput, SummaryView>, ISummaryTrain
{
    protected override Task<Either<Exception, SummaryView>> Junctions() => Chain<ReadSummary>().Resolve();
}
