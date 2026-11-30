using Ollo.Auth;
using Ollo.Trains.Commands;
using Ollo.Trains.Vault.Junctions;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Vault;

/// <summary>
/// The page's Sync now: moves the vault to SyncRequested and leaves the request where the Mac's sync job looks each
/// run. Refused as <c>NOT_SET_UP</c> before the vault has a remote, and <c>SYNCING</c> while one is under way.
/// </summary>
[TraxAuthorize(Roles = OlloRoles.User)]
[TraxMutation(GraphQLOperation.Run, Description = "Asks the Mac to sync the notes vault with its GitHub repo")]
public class RequestSyncTrain : ServiceTrain<RequestSyncInput, MeetingAnswer>, IRequestSyncTrain
{
    protected override Task<Either<Exception, MeetingAnswer>> Junctions() => Chain<FireRequest>().Resolve();
}
