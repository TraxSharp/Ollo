namespace Ollo.Tests.ContextServers.Contract.Briefs.Brief;

/// <summary>Answers Query.brief. What waits on the caller, in these repositories (none: everything). Feature `brief`.</summary>
public interface IBriefTrain
    : global::Trax.Effect.Services.ServiceTrain.IServiceTrain<BriefInput, global::Ollo.Tests.ContextServers.Contract.Models.Brief>;
