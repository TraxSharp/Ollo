using Ollo.Auth;
using Ollo.Trains.Brief.Junctions;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Brief;

/// <summary>What to have in front of you as a project's meeting starts: its open action items and recent decisions.</summary>
[TraxAuthorize(Roles = OlloRoles.User)]
[TraxQuery(Namespace = "meetings", Description = "A project's open action items and recent decisions, before its next meeting")]
public class BriefTrain : ServiceTrain<BriefInput, BriefView>, IBriefTrain
{
    protected override Task<Either<Exception, BriefView>> Junctions() => Chain<ReadBrief>().Resolve();
}
