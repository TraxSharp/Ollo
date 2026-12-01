using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Notes;

public interface IWithdrawnNotesTrain : IServiceTrain<WithdrawnNotesInput, WithdrawnNotesView>;
