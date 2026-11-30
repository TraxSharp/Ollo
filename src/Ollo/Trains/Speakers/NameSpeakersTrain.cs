using Ollo.Auth;
using Ollo.Trains.Commands;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Speakers;

/// <summary>Names a meeting's speakers; the page, its note and its next summary use the names.</summary>
[TraxAuthorize(Roles = OlloRoles.User)]
[TraxMutation(GraphQLOperation.Run, Description = "Gives a meeting's speakers names")]
public class NameSpeakersTrain : ServiceTrain<NameSpeakersCommand, MeetingAnswer>, INameSpeakersTrain
{
    protected override Task<Either<Exception, MeetingAnswer>> Junctions() => Chain<FireNameSpeakers>().Resolve();
}
