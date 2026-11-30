using Ollo.Auth;
using Ollo.Trains.Commands;
using Ollo.Trains.Vault.Junctions;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Vault;

/// <summary>The Mac's sync job, during a sync the page asked for: Started, then Finished or Fail on the vault.</summary>
[TraxAuthorize(Roles = OlloRoles.Sync)]
[TraxMutation(GraphQLOperation.Run, Description = "Reports a step of a notes vault sync")]
public class SyncProgressTrain : ServiceTrain<SyncProgressInput, MeetingAnswer>, ISyncProgressTrain
{
    protected override Task<Either<Exception, MeetingAnswer>> Junctions() => Chain<FireProgress>().Resolve();
}
