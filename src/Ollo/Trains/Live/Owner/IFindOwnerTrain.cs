using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Live.Owner;

public interface IFindOwnerTrain : IServiceTrain<TakenOn, TaskOwner>;
