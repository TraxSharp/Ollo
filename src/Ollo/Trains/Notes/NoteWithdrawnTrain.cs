using Ollo.Auth;
using Ollo.Trains.Commands;
using Ollo.Trains.Notes.Junctions;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Notes;

/// <summary>The sync job deleted a discarded meeting's note from the vault; the note is gone for good.</summary>
[TraxAuthorize(Roles = OlloRoles.Sync)]
[TraxMutation(GraphQLOperation.Run, Description = "Says the Mac deleted a discarded meeting's note from the vault")]
public class NoteWithdrawnTrain : ServiceTrain<NoteWithdrawnInput, MeetingAnswer>, INoteWithdrawnTrain
{
    protected override Task<Either<Exception, MeetingAnswer>> Junctions() => Chain<FireRemoved>().Resolve();
}
