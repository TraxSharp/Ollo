using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Commands.Retry;

public interface IRetryMeetingTrain : IServiceTrain<RetryMeetingInput, MeetingAnswer>;
