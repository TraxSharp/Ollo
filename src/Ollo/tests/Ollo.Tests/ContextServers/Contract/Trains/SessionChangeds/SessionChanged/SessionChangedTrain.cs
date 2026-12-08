using Ollo.Tests.ContextServers.Contract.SessionChangeds.SessionChanged.Junctions;

namespace Ollo.Tests.ContextServers.Contract.SessionChangeds.SessionChanged;

/// <summary>Answers each event on the topic of Subscription.sessionChanged for its subscriber. Pushed when a session the caller has joined changes: its state, its targets, its actions, its people. Refused for a session the caller hasn't joined. Ollo re-reads `session` when the socket is refused or drops, and every 60 seconds while there is no socket.</summary>
// [TraxAuthorize] admits any signed-in caller. Decide who may call this field: narrow it with Roles
// or Policy, or mark the train [TraxAllowAnonymous] instead if anyone may, as the schema may say.
[global::Trax.Effect.Attributes.TraxAuthorize]
public class SessionChangedTrain
    : global::Trax.Effect.Services.ServiceTrain.ServiceTrain<SessionChangedInput, global::Ollo.Tests.ContextServers.Contract.Models.Session>,
        ISessionChangedTrain
{
    protected override global::System.Threading.Tasks.Task<
        global::Trax.Core.Functional.Either<global::System.Exception, global::Ollo.Tests.ContextServers.Contract.Models.Session>
    > Junctions() => Chain<SessionChangedJunction>().Resolve();
}
