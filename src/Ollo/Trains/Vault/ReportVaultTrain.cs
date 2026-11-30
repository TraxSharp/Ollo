using Ollo.Auth;
using Ollo.Trains.Commands;
using Ollo.Trains.Vault.Junctions;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Vault;

/// <summary>The Mac's sync job, when the vault changed (and every 10 minutes): what it has, checked without the network.</summary>
[TraxAuthorize(Roles = OlloRoles.Sync)]
[TraxMutation(GraphQLOperation.Run, Description = "Reports the notes vault's local git state")]
public class ReportVaultTrain : ServiceTrain<ReportVaultInput, MeetingAnswer>, IReportVaultTrain
{
    protected override Task<Either<Exception, MeetingAnswer>> Junctions() => Chain<FireReport>().Resolve();
}
