using Ollo.Tests.ContextServers.Contract.Sessions.Session.Junctions;

namespace Ollo.Tests.ContextServers.Contract.Sessions.Session;

/// <summary>Answers Query.session. One live session as the caller sees it now, targets included. Ollo reads it on join, after each contribution, on refresh, and when the push is refused or lost. Feature `sessions`.</summary>
// [TraxAuthorize] admits any signed-in caller. Decide who may call this field: narrow it with Roles
// or Policy, or mark the train [TraxAllowAnonymous] instead if anyone may, as the schema may say.
[global::Trax.Effect.Attributes.TraxAuthorize]
public class SessionTrain
    : global::Trax.Effect.Services.ServiceTrain.ServiceTrain<SessionInput, global::Ollo.Tests.ContextServers.Contract.Models.Session?>,
        ISessionTrain
{
    protected override global::System.Threading.Tasks.Task<
        global::Trax.Core.Functional.Either<global::System.Exception, global::Ollo.Tests.ContextServers.Contract.Models.Session?>
    > Junctions() => Chain<SessionJunction>().Resolve();
}
