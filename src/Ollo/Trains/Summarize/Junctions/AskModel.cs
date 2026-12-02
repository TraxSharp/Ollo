using Ollo.Summaries;
using Trax.Effect.Services.EffectJunction;

namespace Ollo.Trains.Summarize.Junctions;

/// <summary>
/// One call per part, then (for more than one part) a call that merges the parts' notes, turn numbers kept. The meeting's
/// type adds its sections to what the model is asked for.
/// </summary>
public class AskModel(ModelClient model) : EffectJunction<TranscriptForModel, SummaryDraft>
{
    private const int AnswerTokens = 7000;

    public override async Task<SummaryDraft> Run(TranscriptForModel input)
    {
        if (input.Parts.Count == 0)
            return new SummaryDraft(input.Sha256, new MeetingNotes { Gist = "No speech was found in this recording.", Tags = [] }, Parts: 0, input.Turns);
        var system = NotesPrompt.SystemFor(input.Type);
        var schema = NotesPrompt.SchemaFor(input.Type);
        var notes = new List<ModelNotes>(input.Parts.Count);
        for (var i = 0; i < input.Parts.Count; i++)
            notes.Add(
                await model
                    .Ask<ModelNotes>(system, NotesPrompt.ForPart(input.About, input.Parts[i], i, input.Parts.Count), schema, AnswerTokens, CancellationToken)
                    .ConfigureAwait(false)
            );
        var whole = notes.Count == 1
            ? notes[0]
            : await model
                .Ask<ModelNotes>(system, NotesPrompt.ForMerge(input.About, notes), schema, AnswerTokens, CancellationToken)
                .ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(whole.Gist) && string.IsNullOrWhiteSpace(whole.Summary))
            throw new InvalidDataException("The model's notes were empty.");
        return new SummaryDraft(input.Sha256, whole.ToNotes(input.Turns, input.Type), input.Parts.Count, input.Turns);
    }
}
