using Ollo.Auth;
using Ollo.Trains.Commands;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Types;

/// <summary>
/// Sets a meeting's type, from the brief while recording or the meeting panel. A meeting already summarized keeps its
/// summary until you summarize it again (<c>summarizeMeeting</c>).
/// </summary>
[TraxAuthorize(Roles = OlloRoles.User)]
[TraxMutation(GraphQLOperation.Run, Description = "Sets the type of a meeting, which shapes its summary")]
public class SetMeetingTypeTrain : ServiceTrain<SetMeetingTypeCommand, MeetingAnswer>, ISetMeetingTypeTrain
{
    protected override Task<Either<Exception, MeetingAnswer>> Junctions() => Chain<FireMeetingType>().Resolve();
}
