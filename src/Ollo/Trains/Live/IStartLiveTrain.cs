using Ollo.Trains.Commands;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Live;

public interface IStartLiveTrain : IServiceTrain<StartLiveInput, MeetingAnswer>;
