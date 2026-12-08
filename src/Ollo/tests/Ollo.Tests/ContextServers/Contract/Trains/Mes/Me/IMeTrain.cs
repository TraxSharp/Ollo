namespace Ollo.Tests.ContextServers.Contract.Mes.Me;

/// <summary>Answers Query.me. Who Ollo is signed in as, shown in Settings.</summary>
public interface IMeTrain
    : global::Trax.Effect.Services.ServiceTrain.IServiceTrain<MeInput, global::Ollo.Tests.ContextServers.Contract.Models.Person>;
