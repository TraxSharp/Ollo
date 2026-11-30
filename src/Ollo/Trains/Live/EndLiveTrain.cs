using Ollo.Auth;
using Ollo.Trains.Commands;
using Ollo.Trains.Live.Junctions;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Live;

/// <summary>The page pressed Stop: ends the Live machine, and decodes what was still mid-sentence.</summary>
[TraxAuthorize(Roles = OlloRoles.User)]
[TraxMutation(GraphQLOperation.Run, Description = "Ends live transcription when the recording stops")]
public class EndLiveTrain : ServiceTrain<EndLiveInput, MeetingAnswer>, IEndLiveTrain
{
    protected override Task<Either<Exception, MeetingAnswer>> Junctions() => Chain<CloseLive>().Resolve();
}
