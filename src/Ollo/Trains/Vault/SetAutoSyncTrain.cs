using Ollo.Auth;
using Ollo.Trains.Commands;
using Ollo.Trains.Vault.Junctions;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Vault;

/// <summary>The page's Auto-sync switch: on, the Mac's sync job syncs once notes have been quiet a few minutes.</summary>
[TraxAuthorize(Roles = OlloRoles.User)]
[TraxMutation(GraphQLOperation.Run, Description = "Turns automatic syncing of the notes vault on or off")]
public class SetAutoSyncTrain : ServiceTrain<SetAutoSyncInput, MeetingAnswer>, ISetAutoSyncTrain
{
    protected override Task<Either<Exception, MeetingAnswer>> Junctions() => Chain<FireSetAutoSync>().Resolve();
}
