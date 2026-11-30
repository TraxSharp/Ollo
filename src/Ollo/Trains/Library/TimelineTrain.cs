using Ollo.Auth;
using Ollo.Catalog;
using Trax.Core.Functional;
using Trax.Core.Junction;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Library;

/// <summary>Every meeting with how it is filed, and every project: what the page's timeline draws.</summary>
[TraxAuthorize(Roles = OlloRoles.User)]
[TraxQuery(Namespace = "meetings", Description = "Lists every meeting with its filing, and every project")]
public class TimelineTrain : ServiceTrain<TimelineInput, TimelineView>, ITimelineTrain
{
    protected override Task<Either<Exception, TimelineView>> Junctions() => Chain<ReadTimeline>().Resolve();
}
