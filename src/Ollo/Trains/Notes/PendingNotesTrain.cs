using Ollo.Auth;
using Ollo.Trains.Notes.Junctions;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Notes;

/// <summary>The sync job's question each time the app's outbox changed: which notes are offered.</summary>
[TraxAuthorize(Roles = OlloRoles.Sync)]
[TraxQuery(Namespace = "meetings", Description = "Notes offered to the Mac and not yet fetched")]
public class PendingNotesTrain : ServiceTrain<PendingNotesInput, PendingNotesView>, IPendingNotesTrain
{
    protected override Task<Either<Exception, PendingNotesView>> Junctions() => Chain<ListPendingNotes>().Resolve();
}
