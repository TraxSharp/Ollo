namespace Ollo.Tests.ContextServers.Contract.Servers.Server;

/// <summary>Answers Query.server. Discovery. Needs no sign-in. Ollo keeps it 15 minutes.</summary>
public interface IServerTrain
    : global::Trax.Effect.Services.ServiceTrain.IServiceTrain<ServerInput, global::Ollo.Tests.ContextServers.Contract.Models.Server>;
