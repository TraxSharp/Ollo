using Ollo.Auth;
using Ollo.Trains.Commands;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Marks;

/// <summary>Saves your notes at moments in a meeting; the page, its note, search, questions and the next summary use them.</summary>
[TraxAuthorize(Roles = OlloRoles.User)]
[TraxMutation(GraphQLOperation.Run, Description = "Saves your notes at moments in a meeting")]
public class SaveMarksTrain : ServiceTrain<SaveMarksCommand, MeetingAnswer>, ISaveMarksTrain
{
    protected override Task<Either<Exception, MeetingAnswer>> Junctions() => Chain<FireMarks>().Resolve();
}
