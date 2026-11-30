using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Notes;

public interface IPendingNotesTrain : IServiceTrain<PendingNotesInput, PendingNotesView>;
