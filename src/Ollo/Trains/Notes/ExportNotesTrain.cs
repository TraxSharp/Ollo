using Ollo.Trains.Notes.Junctions;
using Trax.Core.Functional;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Notes;

/// <summary>
/// Every 20 s (scheduled in Program.cs): writes each transcribed meeting's Obsidian note and, when its text changed
/// (a new summary, an edit on the page or in Obsidian), offers the new version on its Note machine. First it tidies the
/// notes folder and withdraws any discarded meeting's note a discard missed (<see cref="TidyNotes"/>), and clears the
/// copies of meetings' words the run history still holds (<see cref="ForgetContent"/>). Not on the schema.
/// </summary>
public class ExportNotesTrain : ServiceTrain<ExportNotesInput, ExportNotesOutput>, IExportNotesTrain
{
    protected override Task<Either<Exception, ExportNotesOutput>> Junctions() => Chain<TidyNotes>().Chain<ForgetContent>().Chain<OfferChangedNotes>().Resolve();
}
