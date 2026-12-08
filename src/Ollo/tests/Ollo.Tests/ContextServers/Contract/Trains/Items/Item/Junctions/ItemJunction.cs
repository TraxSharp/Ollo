using Trax.Core.Junction;
using Models = Ollo.Tests.ContextServers.Contract.Models;

namespace Ollo.Tests.ContextServers.Contract.Items.Item.Junctions;

public sealed class ItemJunction(FakeServer server) : Junction<ItemInput, Models.Item?>
{
    public override Task<Models.Item?> Run(ItemInput input) => Task.FromResult<Models.Item?>(ContractAnswers.Item(server, input.Owner, input.Repo, input.Number));
}
