using Ollo.Tests.ContextServers.Contract.Items.Item.Junctions;

namespace Ollo.Tests.ContextServers.Contract.Items.Item;

/// <summary>Answers Query.item. An item, or null when the server doesn't know it or the caller may not see it.</summary>
// [TraxAuthorize] admits any signed-in caller. Decide who may call this field: narrow it with Roles
// or Policy, or mark the train [TraxAllowAnonymous] instead if anyone may, as the schema may say.
[global::Trax.Effect.Attributes.TraxAuthorize]
public class ItemTrain
    : global::Trax.Effect.Services.ServiceTrain.ServiceTrain<ItemInput, global::Ollo.Tests.ContextServers.Contract.Models.Item?>,
        IItemTrain
{
    protected override global::System.Threading.Tasks.Task<
        global::Trax.Core.Functional.Either<global::System.Exception, global::Ollo.Tests.ContextServers.Contract.Models.Item?>
    > Junctions() => Chain<ItemJunction>().Resolve();
}
