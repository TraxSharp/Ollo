using Ollo.Summaries;
using Trax.Effect.Services.EffectJunction;

namespace Ollo.Trains.Summarize.Junctions;

/// <summary>One call per part, then (for more than one part) a call that merges the parts' notes.</summary>
public class AskModel(ModelClient model) : EffectJunction<TranscriptForModel, SummaryDraft>
{
    private const int AnswerTokens = 6000;

    public override async Task<SummaryDraft> Run(TranscriptForModel input)
    {
        if (input.Parts.Count == 0)
            return new SummaryDraft(input.Sha256, new MeetingNotes { Gist = "No speech was found in this recording.", Tags = [] }, Parts: 0);
        var notes = new List<MeetingNotes>(input.Parts.Count);
        for (var i = 0; i < input.Parts.Count; i++)
            notes.Add(
                await model
                    .Ask<MeetingNotes>(NotesPrompt.System, NotesPrompt.ForPart(input.About, input.Parts[i], i, input.Parts.Count), NotesPrompt.Schema, AnswerTokens, CancellationToken)
                    .ConfigureAwait(false)
            );
        var whole = notes.Count == 1
            ? notes[0]
            : await model
                .Ask<MeetingNotes>(NotesPrompt.System, NotesPrompt.ForMerge(input.About, notes), NotesPrompt.Schema, AnswerTokens, CancellationToken)
                .ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(whole.Gist) && string.IsNullOrWhiteSpace(whole.Summary))
            throw new InvalidDataException("The model's notes were empty.");
        return new SummaryDraft(input.Sha256, whole, input.Parts.Count);
    }
}
