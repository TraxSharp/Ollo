using Ollo.Auth;
using Ollo.Trains.Commands;
using Ollo.Trains.Notes.Junctions;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Notes;

/// <summary>
/// A note in the vault for a meeting this app doesn't have (recorded by another copy of Ollo, or before a reinstall):
/// the sync job copied it into <c>notes-in/&lt;sha256&gt;</c>. The app brings the meeting back from it, summarized,
/// without its audio. A meeting it already has is left alone (<c>KNOWN</c>). The sync key may do this and nothing more.
/// </summary>
[TraxAuthorize(Roles = OlloRoles.Sync)]
[TraxMutation(GraphQLOperation.Run, Description = "Brings a meeting back from its Obsidian note")]
public class NoteImportedTrain : ServiceTrain<NoteImportedInput, MeetingAnswer>, INoteImportedTrain
{
    protected override Task<Either<Exception, MeetingAnswer>> Junctions() => Chain<ImportNote>().Resolve();
}
