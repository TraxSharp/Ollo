using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Commands.Record;

public interface IRecordingUploadedTrain : IServiceTrain<RecordingUploadedInput, MeetingAnswer>;
