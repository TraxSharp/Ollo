using Trax.Core.Junction;
using Models = Ollo.Tests.ContextServers.Contract.Models;

namespace Ollo.Tests.ContextServers.Contract.Repositories.Repositories.Junctions;

public sealed class RepositoriesJunction : Junction<RepositoriesInput, IReadOnlyList<Models.Repository>>
{
    public override Task<IReadOnlyList<Models.Repository>> Run(RepositoriesInput input) => Task.FromResult<IReadOnlyList<Models.Repository>>(ContractAnswers.Repositories());
}
