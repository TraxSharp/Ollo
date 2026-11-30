using Ollo.Auth;
using Ollo.Trains.Commands.Arrived.Junctions;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Commands.Arrived;

/// <summary>
/// The sync job says the copy finished. The app hashes what landed in intake, and only a match moves the meeting
/// to <c>Transcribing</c>, which queues the Transcribe run.
/// </summary>
[TraxAuthorize(Roles = OlloRoles.Sync)]
[TraxMutation(GraphQLOperation.Run, Description = "Says an announced recording finished copying in")]
public class MeetingArrivedTrain : ServiceTrain<MeetingArrivedInput, MeetingAnswer>, IMeetingArrivedTrain
{
    protected override Task<Either<Exception, MeetingAnswer>> Junctions() =>
        Chain<CheckAndAdvance>().Resolve();
}
