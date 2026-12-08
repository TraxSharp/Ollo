using Ollo.Tests.ContextServers.Contract.Servers.Server.Junctions;

namespace Ollo.Tests.ContextServers.Contract.Servers.Server;

/// <summary>Answers Query.server. Discovery. Needs no sign-in. Ollo keeps it 15 minutes.</summary>
// Discovery needs no sign-in, as the schema says.
[global::Trax.Effect.Attributes.TraxAllowAnonymous]
public class ServerTrain
    : global::Trax.Effect.Services.ServiceTrain.ServiceTrain<ServerInput, global::Ollo.Tests.ContextServers.Contract.Models.Server>,
        IServerTrain
{
    protected override global::System.Threading.Tasks.Task<
        global::Trax.Core.Functional.Either<global::System.Exception, global::Ollo.Tests.ContextServers.Contract.Models.Server>
    > Junctions() => Chain<ServerJunction>().Resolve();
}
