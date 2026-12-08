using Trax.Core.Junction;
using Models = Ollo.Tests.ContextServers.Contract.Models;

namespace Ollo.Tests.ContextServers.Contract.Briefs.Brief.Junctions;

public sealed class BriefJunction : Junction<BriefInput, Models.Brief>
{
    public override Task<Models.Brief> Run(BriefInput input) => Task.FromResult<Models.Brief>(ContractAnswers.Brief());
}
