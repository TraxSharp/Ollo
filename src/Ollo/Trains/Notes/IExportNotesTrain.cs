using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Notes;

public interface IExportNotesTrain : IServiceTrain<ExportNotesInput, ExportNotesOutput>;
