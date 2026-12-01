using Ollo.Trains.Commands;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Notes;

public interface INoteWithdrawnTrain : IServiceTrain<NoteWithdrawnInput, MeetingAnswer>;
