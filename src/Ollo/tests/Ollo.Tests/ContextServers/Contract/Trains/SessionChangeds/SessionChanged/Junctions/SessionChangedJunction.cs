using Trax.Core.Exceptions;
using Trax.Core.Junction;
using Models = Ollo.Tests.ContextServers.Contract.Models;

namespace Ollo.Tests.ContextServers.Contract.SessionChangeds.SessionChanged.Junctions;

public sealed class SessionChangedJunction : Junction<SessionChangedInput, Models.Session>
{
    public override Task<Models.Session> Run(SessionChangedInput input) => throw new TrainException("Live sessions are on version 1 here.");
}
