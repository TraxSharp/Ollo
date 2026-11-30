using Ollo.Auth;
using Ollo.Trains.Commands.Discard.Junctions;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Commands.Discard;

/// <summary>Drops a meeting. Refused while Transcribe is running; cancel the run from the console first.</summary>
[TraxAuthorize(Roles = OlloRoles.User)]
[TraxMutation(GraphQLOperation.Run, Description = "Discards a meeting")]
public class DiscardMeetingTrain : ServiceTrain<DiscardMeetingInput, MeetingAnswer>, IDiscardMeetingTrain
{
    protected override Task<Either<Exception, MeetingAnswer>> Junctions() =>
        Chain<FireDiscard>().Resolve();
}
