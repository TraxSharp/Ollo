using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Health;

public interface IHealthTrain : IServiceTrain<HealthInput, HealthOutput>;
