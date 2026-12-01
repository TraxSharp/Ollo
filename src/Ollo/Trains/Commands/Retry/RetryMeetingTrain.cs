using Ollo.Auth;
using Ollo.Trains.Commands.Retry.Junctions;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Commands.Retry;

/// <summary>Runs Transcribe again for a meeting whose run failed or was cancelled.</summary>
[TraxAuthorize(Roles = OlloRoles.User)]
[TraxMutation(GraphQLOperation.Run, Description = "Transcribes a failed or cancelled meeting again, or, without the speech tools, has it wait for them")]
public class RetryMeetingTrain : ServiceTrain<RetryMeetingInput, MeetingAnswer>, IRetryMeetingTrain
{
    protected override Task<Either<Exception, MeetingAnswer>> Junctions() =>
        Chain<FireRetry>().Resolve();
}
