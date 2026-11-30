using Ollo.Trains.Commands;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Speakers;

public interface INameSpeakersTrain : IServiceTrain<NameSpeakersCommand, MeetingAnswer>;
