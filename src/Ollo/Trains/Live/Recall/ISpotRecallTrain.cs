using Ollo.Trains.Live.Tag;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Live.Recall;

public interface ISpotRecallTrain : IServiceTrain<LiveWindow, RecallSpotted>;
