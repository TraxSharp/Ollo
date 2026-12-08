using Trax.Core.Junction;
using Models = Ollo.Tests.ContextServers.Contract.Models;

namespace Ollo.Tests.ContextServers.Contract.Mes.Me.Junctions;

public sealed class MeJunction : Junction<MeInput, Models.Person>
{
    public override Task<Models.Person> Run(MeInput input) => Task.FromResult<Models.Person>(ContractAnswers.Me());
}
