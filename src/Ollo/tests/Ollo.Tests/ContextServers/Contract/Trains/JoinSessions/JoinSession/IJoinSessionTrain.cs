namespace Ollo.Tests.ContextServers.Contract.JoinSessions.JoinSession;

/// <summary>Answers Mutation.joinSession. Join a session, only when the person presses Join. Feature `sessions`.</summary>
public interface IJoinSessionTrain
    : global::Trax.Effect.Services.ServiceTrain.IServiceTrain<global::Ollo.Tests.ContextServers.Contract.Models.JoinInput, global::Ollo.Tests.ContextServers.Contract.Models.SessionResult>;
