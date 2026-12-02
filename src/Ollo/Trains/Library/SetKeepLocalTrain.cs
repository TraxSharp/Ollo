using Ollo.Auth;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Library;

/// <summary>Marks a project "Keep local" (its meetings never go to the cloud model), or clears the mark.</summary>
[TraxAuthorize(Roles = OlloRoles.User)]
[TraxMutation(GraphQLOperation.Run, Description = "Keeps a project's meetings off the cloud model, or lets them go to it")]
public class SetKeepLocalTrain : ServiceTrain<SetKeepLocalCommand, ProjectAnswer>, ISetKeepLocalTrain
{
    protected override Task<Either<Exception, ProjectAnswer>> Junctions() => Chain<FireKeepLocal>().Resolve();
}
