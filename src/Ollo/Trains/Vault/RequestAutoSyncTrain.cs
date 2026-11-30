using Ollo.Auth;
using Ollo.Trains.Commands;
using Ollo.Trains.Vault.Junctions;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Vault;

/// <summary>
/// The Mac's sync job, once the vault's notes have been quiet a few minutes: the same request as Sync now, marked as
/// automatic. Refused as <c>AUTO_SYNC_OFF</c> when you turned auto-sync off on the page.
/// </summary>
[TraxAuthorize(Roles = OlloRoles.Sync)]
[TraxMutation(GraphQLOperation.Run, Description = "Asks for an automatic sync of the notes vault")]
public class RequestAutoSyncTrain : ServiceTrain<RequestAutoSyncInput, MeetingAnswer>, IRequestAutoSyncTrain
{
    protected override Task<Either<Exception, MeetingAnswer>> Junctions() => Chain<FireAutoRequest>().Resolve();
}
