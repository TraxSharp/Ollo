using Trax.Core.Junction;
using Models = Ollo.Tests.ContextServers.Contract.Models;

namespace Ollo.Tests.ContextServers.Contract.Contributes.Contribute.Junctions;

public sealed class ContributeJunction : Junction<Models.ContributeInput, Models.ContributionResult>
{
    public override Task<Models.ContributionResult> Run(Models.ContributeInput input) => Task.FromResult<Models.ContributionResult>(new Models.ContributionResult { Outcome = Models.SendOutcome.Refused, Problem = ContractAnswers.NoSessions });
}
