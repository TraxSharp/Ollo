using Ollo.Auth;
using Ollo.Trains.Commands;
using Ollo.Trains.Notes.Junctions;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Notes;

/// <summary>
/// You edited a meeting's note in Obsidian; the sync job copied it into <c>notes-in/&lt;sha256&gt;</c>. The app reads
/// back the title, date, project, tags, My notes and ticked action items, and files the meeting with them, as the
/// page's Save does. The sync key may do this and nothing more: it cannot discard, archive or read through GraphQL.
/// </summary>
[TraxAuthorize(Roles = OlloRoles.Sync)]
[TraxMutation(GraphQLOperation.Run, Description = "Files a meeting with the edits made to its note in Obsidian")]
public class NoteEditedTrain : ServiceTrain<NoteEditedInput, MeetingAnswer>, INoteEditedTrain
{
    protected override Task<Either<Exception, MeetingAnswer>> Junctions() => Chain<ApplyNoteEdit>().Resolve();
}
