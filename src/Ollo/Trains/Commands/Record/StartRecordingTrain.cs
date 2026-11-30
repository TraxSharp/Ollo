using Ollo.Auth;
using Ollo.Trains.Commands.Record.Junctions;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Commands.Record;

/// <summary>
/// The page's recorder, after Stop: creates the recording's Meeting in <c>Announced</c>, marked as the two-channel
/// kind (you on the left, the call on the right). Only then does the page upload it, to <c>PUT /recordings/{sha256}</c>,
/// which takes it only while the meeting is <c>Announced</c> and the size and hash match. The sync job's
/// <c>announceMeeting</c> for the page; the user's key, not the sync key.
/// </summary>
[TraxAuthorize(Roles = OlloRoles.User)]
[TraxMutation(GraphQLOperation.Run, Description = "Announces a recording the page made, before it uploads it")]
public class StartRecordingTrain : ServiceTrain<StartRecordingInput, MeetingAnswer>, IStartRecordingTrain
{
    protected override Task<Either<Exception, MeetingAnswer>> Junctions() =>
        Chain<StartRecording>().Resolve();
}
