using Ollo.Auth;
using Ollo.Trains.Commands;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Library;

/// <summary>
/// The page's Summarize again (or Summarize now, for a failed one): moves the meeting to Summarizing if the model is
/// there. Refused as <c>MODEL_UNAVAILABLE</c> while the model server is off, and as <c>MODEL_BUSY</c> while another summary runs.
/// </summary>
[TraxAuthorize(Roles = OlloRoles.User)]
[TraxMutation(GraphQLOperation.Run, Description = "Summarizes a transcribed meeting again")]
public class SummarizeMeetingTrain : ServiceTrain<SummarizeMeetingInput, MeetingAnswer>, ISummarizeMeetingTrain
{
    protected override Task<Either<Exception, MeetingAnswer>> Junctions() => Chain<FireSummarize>().Resolve();
}
