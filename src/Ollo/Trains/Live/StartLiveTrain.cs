using Ollo.Auth;
using Ollo.Trains.Commands;
using Ollo.Trains.Live.Junctions;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Live;

/// <summary>
/// The page pressed Record: starts the recording's Live machine and opens its session, so <c>POST /live/{id}/audio</c>
/// takes audio. Starting it again while Live (a reconnect) is fine; once Ended it answers <c>ENDED</c>.
/// </summary>
[TraxAuthorize(Roles = OlloRoles.User)]
[TraxMutation(GraphQLOperation.Run, Description = "Opens live transcription for a recording that just started")]
public class StartLiveTrain : ServiceTrain<StartLiveInput, MeetingAnswer>, IStartLiveTrain
{
    protected override Task<Either<Exception, MeetingAnswer>> Junctions() => Chain<OpenLive>().Resolve();
}
