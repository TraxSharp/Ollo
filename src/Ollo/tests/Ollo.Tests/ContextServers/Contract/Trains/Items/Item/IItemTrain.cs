namespace Ollo.Tests.ContextServers.Contract.Items.Item;

/// <summary>Answers Query.item. An item, or null when the server doesn't know it or the caller may not see it.</summary>
public interface IItemTrain
    : global::Trax.Effect.Services.ServiceTrain.IServiceTrain<ItemInput, global::Ollo.Tests.ContextServers.Contract.Models.Item?>;
