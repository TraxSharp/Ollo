using Ollo.Auth;
using Ollo.Trains.Commands;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Library;

/// <summary>Ticks (or unticks) one action item; the meeting's Obsidian note shows it on its next version.</summary>
[TraxAuthorize(Roles = OlloRoles.User)]
[TraxMutation(GraphQLOperation.Run, Description = "Marks one of a meeting's action items done or not")]
public class SetActionDoneTrain : ServiceTrain<SetActionDoneInput, MeetingAnswer>, ISetActionDoneTrain
{
    protected override Task<Either<Exception, MeetingAnswer>> Junctions() => Chain<FireSetDone>().Resolve();
}
