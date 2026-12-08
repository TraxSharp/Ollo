using Trax.Core.Junction;
using Models = Ollo.Tests.ContextServers.Contract.Models;

namespace Ollo.Tests.ContextServers.Contract.JoinSessions.JoinSession.Junctions;

public sealed class JoinSessionJunction : Junction<Models.JoinInput, Models.SessionResult>
{
    public override Task<Models.SessionResult> Run(Models.JoinInput input) => Task.FromResult<Models.SessionResult>(new Models.SessionResult { Problem = ContractAnswers.NoSessions });
}
