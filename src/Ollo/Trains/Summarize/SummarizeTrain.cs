using Ollo.Trains.Summarize.Junctions;
using Trax.Core.Functional;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Summarize;

/// <summary>
/// Turns a transcript into notes (gist, summary, decisions, action items, open questions) with the local model in LM
/// Studio. A transcript too long for one call is summarized in parts, then the parts' notes are merged.
/// </summary>
/// <remarks>
/// Invoked by the Meeting machine's <c>Summarizing</c> state, which is entered only while the ModelLink is Available
/// (the health train and <c>summarizeMeeting</c> check). Not on the schema. Safe to repeat: it writes only the meeting's
/// own summary files.
/// </remarks>
public class SummarizeTrain : ServiceTrain<SummarizeInput, SummarizeOutput>, ISummarizeTrain
{
    protected override Task<Either<Exception, SummarizeOutput>> Junctions() =>
        Chain<LoadTranscript>().Chain<AskModel>().Chain<WriteSummary>().Resolve();
}
