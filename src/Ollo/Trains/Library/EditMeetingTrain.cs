using Ollo.Audio;
using Ollo.Auth;
using Ollo.Catalog;
using Ollo.Machines;
using Ollo.Trains.Commands;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.EffectJunction;
using Trax.Effect.Services.ServiceTrain;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Library;

/// <summary>Files a meeting: title, when it was recorded, project, tags, notes. An Edit on its entry machine.</summary>
[TraxAuthorize(Roles = OlloRoles.User)]
[TraxMutation(GraphQLOperation.Run, Description = "Sets a meeting's title, time, project, tags and notes")]
public class EditMeetingTrain : ServiceTrain<EditMeetingInput, MeetingAnswer>, IEditMeetingTrain
{
    protected override Task<Either<Exception, MeetingAnswer>> Junctions() => Chain<FireEdit>().Resolve();
}
