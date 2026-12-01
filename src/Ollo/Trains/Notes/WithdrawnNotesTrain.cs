using Ollo.Auth;
using Ollo.Trains.Notes.Junctions;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Notes;

/// <summary>The sync job's other question when the outbox changed: which discarded meetings' notes to delete from the vault.</summary>
[TraxAuthorize(Roles = OlloRoles.Sync)]
[TraxQuery(Namespace = "meetings", Description = "Notes of discarded meetings, still to be deleted from the vault")]
public class WithdrawnNotesTrain : ServiceTrain<WithdrawnNotesInput, WithdrawnNotesView>, IWithdrawnNotesTrain
{
    protected override Task<Either<Exception, WithdrawnNotesView>> Junctions() => Chain<ListWithdrawnNotes>().Resolve();
}
