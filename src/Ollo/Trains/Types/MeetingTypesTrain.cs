using Ollo.Auth;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Types;

/// <summary>The meeting types, built-in and yours, for the page to choose from and change.</summary>
[TraxAuthorize(Roles = OlloRoles.User)]
[TraxQuery(Namespace = "app", Description = "The meeting types that shape a summary")]
public class MeetingTypesTrain : ServiceTrain<MeetingTypesInput, MeetingTypesView>, IMeetingTypesTrain
{
    protected override Task<Either<Exception, MeetingTypesView>> Junctions() => Chain<ReadMeetingTypes>().Resolve();
}
