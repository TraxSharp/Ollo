using Ollo.Auth;
using Ollo.Trains.Library;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Types;

/// <summary>Sets the meeting type a project's meetings get unless one says otherwise.</summary>
[TraxAuthorize(Roles = OlloRoles.User)]
[TraxMutation(GraphQLOperation.Run, Description = "Sets the meeting type a project's meetings get by default")]
public class SetProjectTypeTrain : ServiceTrain<SetProjectTypeCommand, ProjectAnswer>, ISetProjectTypeTrain
{
    protected override Task<Either<Exception, ProjectAnswer>> Junctions() => Chain<FireProjectType>().Resolve();
}
