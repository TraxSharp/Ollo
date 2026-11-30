using Ollo.Trains.Commands;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Library;

public interface ISummarizeMeetingTrain : IServiceTrain<SummarizeMeetingInput, MeetingAnswer>;
