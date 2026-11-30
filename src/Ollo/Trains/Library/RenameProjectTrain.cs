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
[TraxMutation(GraphQLOperation.Run, Description = "Renames a project")]
public class RenameProjectTrain : ServiceTrain<RenameProjectCommand, ProjectAnswer>, IRenameProjectTrain
{
    protected override Task<Either<Exception, ProjectAnswer>> Junctions() => Chain<FireRename>().Resolve();
}
