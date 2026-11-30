using Ollo.Auth;
using Ollo.Machines;
using Ollo.Trains.Commands;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.EffectJunction;
using Trax.Effect.Services.ServiceTrain;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Library;

[TraxAuthorize(Roles = OlloRoles.User)]
[TraxMutation(GraphQLOperation.Run, Description = "Creates a project to file meetings under")]
public class CreateProjectTrain : ServiceTrain<CreateProjectInput, ProjectAnswer>, ICreateProjectTrain
{
    protected override Task<Either<Exception, ProjectAnswer>> Junctions() => Chain<StartProject>().Resolve();
}
