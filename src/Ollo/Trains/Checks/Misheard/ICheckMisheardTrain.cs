using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Checks.Misheard;

public interface ICheckMisheardTrain : IServiceTrain<HeardWords, MisheardVerdict>;
