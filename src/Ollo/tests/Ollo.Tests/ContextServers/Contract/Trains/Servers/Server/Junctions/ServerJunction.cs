using Trax.Core.Junction;
using Models = Ollo.Tests.ContextServers.Contract.Models;

namespace Ollo.Tests.ContextServers.Contract.Servers.Server.Junctions;

public sealed class ServerJunction(FakeServer server) : Junction<ServerInput, Models.Server>
{
    public override Task<Models.Server> Run(ServerInput input) => Task.FromResult<Models.Server>(ContractAnswers.Server(server));
}
