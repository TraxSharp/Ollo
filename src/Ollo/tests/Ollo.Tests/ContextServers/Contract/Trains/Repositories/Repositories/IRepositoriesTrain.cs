namespace Ollo.Tests.ContextServers.Contract.Repositories.Repositories;

/// <summary>Answers Query.repositories. The repositories people may name in a meeting.</summary>
public interface IRepositoriesTrain
    : global::Trax.Effect.Services.ServiceTrain.IServiceTrain<RepositoriesInput, global::System.Collections.Generic.IReadOnlyList<global::Ollo.Tests.ContextServers.Contract.Models.Repository>>;
