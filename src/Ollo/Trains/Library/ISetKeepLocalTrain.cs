using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Library;

public interface ISetKeepLocalTrain : IServiceTrain<SetKeepLocalCommand, ProjectAnswer>;
