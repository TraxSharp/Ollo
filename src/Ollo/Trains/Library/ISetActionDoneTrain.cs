using Ollo.Trains.Commands;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Library;

public interface ISetActionDoneTrain : IServiceTrain<SetActionDoneInput, MeetingAnswer>;
