using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Commands.Announce;

public interface IAnnounceMeetingTrain : IServiceTrain<AnnounceMeetingInput, MeetingAnswer>;
