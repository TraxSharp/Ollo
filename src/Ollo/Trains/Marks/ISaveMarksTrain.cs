using Ollo.Trains.Commands;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Marks;

public interface ISaveMarksTrain : IServiceTrain<SaveMarksCommand, MeetingAnswer>;
