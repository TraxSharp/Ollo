using Ollo.Trains.Commands;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Types;

public interface ISetMeetingTypeTrain : IServiceTrain<SetMeetingTypeCommand, MeetingAnswer>;
