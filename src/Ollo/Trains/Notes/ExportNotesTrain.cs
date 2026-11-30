using Ollo.Trains.Notes.Junctions;
using Trax.Core.Functional;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Notes;

/// <summary>
/// Every 20 s (scheduled in Program.cs): writes each transcribed meeting's Obsidian note and, when its text changed
/// (a new summary, an edit on the page or in Obsidian), offers the new version on its Note machine. Not on the schema.
/// </summary>
public class ExportNotesTrain : ServiceTrain<ExportNotesInput, ExportNotesOutput>, IExportNotesTrain
{
    protected override Task<Either<Exception, ExportNotesOutput>> Junctions() => Chain<OfferChangedNotes>().Resolve();
}
