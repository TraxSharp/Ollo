using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Commands.Record;

public interface IStartRecordingTrain : IServiceTrain<StartRecordingInput, MeetingAnswer>;
