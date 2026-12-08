namespace Ollo.Tests.ContextServers.Contract.LeaveSessions.LeaveSession;

/// <summary>Answers Mutation.leaveSession. Leave a session, when the person presses Leave or the recording stops.</summary>
public interface ILeaveSessionTrain
    : global::Trax.Effect.Services.ServiceTrain.IServiceTrain<global::Ollo.Tests.ContextServers.Contract.Models.LeaveInput, global::Ollo.Tests.ContextServers.Contract.Models.SessionResult>;
