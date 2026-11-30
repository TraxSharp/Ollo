using Ollo.Auth;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Library;

/// <summary>Every summarized meeting's notes (gist, summary, decisions, action items with what is done, questions).</summary>
[TraxAuthorize(Roles = OlloRoles.User)]
[TraxQuery(Namespace = "meetings", Description = "Every summarized meeting's notes")]
public class NotesTrain : ServiceTrain<NotesInput, NotesView>, INotesTrain
{
    protected override Task<Either<Exception, NotesView>> Junctions() => Chain<ReadNotes>().Resolve();
}
