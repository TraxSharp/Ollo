using Trax.Core.Junction;
using Models = Ollo.Tests.ContextServers.Contract.Models;

namespace Ollo.Tests.ContextServers.Contract.Sessions.Session.Junctions;

public sealed class SessionJunction : Junction<SessionInput, Models.Session?>
{
    public override Task<Models.Session?> Run(SessionInput input) => Task.FromResult<Models.Session?>(null);
}
