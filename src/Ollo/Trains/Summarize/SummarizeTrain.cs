using Ollo.Trains.Summarize.Junctions;
using Trax.Core.Functional;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Summarize;

/// <summary>
/// Turns a transcript into notes (gist, summary, decisions, action items, open questions) with the chat model, then
/// notes the issues and pull requests it named (no model), then checks them: each decision and action item against the turns it cites, the words the model thinks were misheard,
/// the project's open action items from earlier meetings, and its earlier decisions. A transcript too long for one call
/// is summarized in parts, then the parts' notes are merged.
/// </summary>
/// <remarks>
/// Invoked by the Meeting machine's <c>Summarizing</c> state, which is entered only while the ModelLink is Available
/// (the health train and <c>summarizeMeeting</c> check). Not on the schema. Safe to repeat: it writes only the meeting's
/// own summary and index files, and ticks earlier action items only when they were reported done.
/// The order keeps the model server's swaps down: the chat model first, then the embedding model, then the decision
/// model for every check. A check the decision model cannot answer is skipped and named in the summary, never fatal.
/// </remarks>
public class SummarizeTrain : ServiceTrain<SummarizeInput, SummarizeOutput>, ISummarizeTrain
{
    protected override Task<Either<Exception, SummarizeOutput>> Junctions() =>
        Chain<LoadTranscript>()
            .Chain<AskModel>()
            .Chain<StartReview>()
            .Chain<SpotReferences>()
            .Chain<IndexMeeting>()
            .Chain<CheckNotes>()
            .Chain<CheckSuggestions>()
            .Chain<FollowUpItems>()
            .Chain<FindReversals>()
            .Chain<SuggestFiling>()
            .Chain<WriteSummary>()
            .Resolve();
}
