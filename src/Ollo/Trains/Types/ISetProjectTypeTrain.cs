using Ollo.Trains.Library;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Types;

public interface ISetProjectTypeTrain : IServiceTrain<SetProjectTypeCommand, ProjectAnswer>;
