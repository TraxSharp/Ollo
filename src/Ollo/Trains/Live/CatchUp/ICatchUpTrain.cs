using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Live.CatchUp;

public interface ICatchUpTrain : IServiceTrain<CatchUpAsk, CatchUpRecap>;
