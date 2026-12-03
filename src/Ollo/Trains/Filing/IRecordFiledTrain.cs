using Ollo.Trains.Commands;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Filing;

public interface IRecordFiledTrain : IServiceTrain<RecordFiledCommand, MeetingAnswer>;
