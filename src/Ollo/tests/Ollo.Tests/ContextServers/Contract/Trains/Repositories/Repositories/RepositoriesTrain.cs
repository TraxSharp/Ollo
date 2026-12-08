using Ollo.Tests.ContextServers.Contract.Repositories.Repositories.Junctions;

namespace Ollo.Tests.ContextServers.Contract.Repositories.Repositories;

/// <summary>Answers Query.repositories. The repositories people may name in a meeting.</summary>
// [TraxAuthorize] admits any signed-in caller. Decide who may call this field: narrow it with Roles
// or Policy, or mark the train [TraxAllowAnonymous] instead if anyone may, as the schema may say.
[global::Trax.Effect.Attributes.TraxAuthorize]
public class RepositoriesTrain
    : global::Trax.Effect.Services.ServiceTrain.ServiceTrain<RepositoriesInput, global::System.Collections.Generic.IReadOnlyList<global::Ollo.Tests.ContextServers.Contract.Models.Repository>>,
        IRepositoriesTrain
{
    protected override global::System.Threading.Tasks.Task<
        global::Trax.Core.Functional.Either<global::System.Exception, global::System.Collections.Generic.IReadOnlyList<global::Ollo.Tests.ContextServers.Contract.Models.Repository>>
    > Junctions() => Chain<RepositoriesJunction>().Resolve();
}
