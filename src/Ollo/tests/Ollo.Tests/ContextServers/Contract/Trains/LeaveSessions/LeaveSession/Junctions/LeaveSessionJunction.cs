using Trax.Core.Junction;
using Models = Ollo.Tests.ContextServers.Contract.Models;

namespace Ollo.Tests.ContextServers.Contract.LeaveSessions.LeaveSession.Junctions;

public sealed class LeaveSessionJunction : Junction<Models.LeaveInput, Models.SessionResult>
{
    public override Task<Models.SessionResult> Run(Models.LeaveInput input) => Task.FromResult<Models.SessionResult>(new Models.SessionResult { Problem = ContractAnswers.NoSessions });
}
