using Ollo.Trains.Commands;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Corrections;

public interface ISaveCorrectionsTrain : IServiceTrain<SaveCorrectionsCommand, MeetingAnswer>;
