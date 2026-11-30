using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Commands.Arrived;

public interface IMeetingArrivedTrain : IServiceTrain<MeetingArrivedInput, MeetingAnswer>;
