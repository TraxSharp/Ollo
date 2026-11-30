using Ollo.Trains.Commands;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Notes;

public interface INoteEditedTrain : IServiceTrain<NoteEditedInput, MeetingAnswer>;
