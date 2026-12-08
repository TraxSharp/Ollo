namespace Ollo.Tests.ContextServers.Contract.Contributes.Contribute;

/// <summary>Answers Mutation.contribute. Send what the person pressed Send on to a session.</summary>
public interface IContributeTrain
    : global::Trax.Effect.Services.ServiceTrain.IServiceTrain<global::Ollo.Tests.ContextServers.Contract.Models.ContributeInput, global::Ollo.Tests.ContextServers.Contract.Models.ContributionResult>;
