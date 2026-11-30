using Ollo.Auth;
using Ollo.Trains.Commands.Announce.Junctions;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Commands.Announce;

/// <summary>
/// The sync job's first move for a new recording: creates its Meeting in <c>Announced</c>. Only after this answers
/// with no problem does the job copy the file into the app, under its hash.
/// </summary>
[TraxAuthorize(Roles = OlloRoles.Sync)]
[TraxMutation(GraphQLOperation.Run, Description = "Announces a recording the Mac is about to copy in")]
public class AnnounceMeetingTrain : ServiceTrain<AnnounceMeetingInput, MeetingAnswer>, IAnnounceMeetingTrain
{
    protected override Task<Either<Exception, MeetingAnswer>> Junctions() =>
        Chain<StartMeeting>().Resolve();
}
