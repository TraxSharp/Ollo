using Ollo.Auth;
using Ollo.Trains.Commands.Record.Junctions;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Commands.Record;

/// <summary>
/// The page says its upload finished. As for the sync job, the app hashes what landed in intake, and only a match moves
/// the meeting to <c>Transcribing</c>.
/// </summary>
[TraxAuthorize(Roles = OlloRoles.User)]
[TraxMutation(GraphQLOperation.Run, Description = "Says a page recording finished uploading")]
public class RecordingUploadedTrain : ServiceTrain<RecordingUploadedInput, MeetingAnswer>, IRecordingUploadedTrain
{
    protected override Task<Either<Exception, MeetingAnswer>> Junctions() =>
        Chain<CheckUpload>().Resolve();
}
