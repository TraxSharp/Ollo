using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Commands.Discard;

public interface IDiscardMeetingTrain : IServiceTrain<DiscardMeetingInput, MeetingAnswer>;
