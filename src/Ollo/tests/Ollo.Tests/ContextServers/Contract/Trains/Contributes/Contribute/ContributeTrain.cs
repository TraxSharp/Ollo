using Ollo.Tests.ContextServers.Contract.Contributes.Contribute.Junctions;

namespace Ollo.Tests.ContextServers.Contract.Contributes.Contribute;

/// <summary>Answers Mutation.contribute. Send what the person pressed Send on to a session.</summary>
// [TraxAuthorize] admits any signed-in caller. Decide who may call this field: narrow it with Roles
// or Policy. The field is idempotent: its answers are kept per caller, so it stays signed-in only.
[global::Trax.Effect.Attributes.TraxAuthorize]
public class ContributeTrain
    : global::Trax.Effect.Services.ServiceTrain.ServiceTrain<global::Ollo.Tests.ContextServers.Contract.Models.ContributeInput, global::Ollo.Tests.ContextServers.Contract.Models.ContributionResult>,
        IContributeTrain
{
    protected override global::System.Threading.Tasks.Task<
        global::Trax.Core.Functional.Either<global::System.Exception, global::Ollo.Tests.ContextServers.Contract.Models.ContributionResult>
    > Junctions() => Chain<ContributeJunction>().Resolve();
}
