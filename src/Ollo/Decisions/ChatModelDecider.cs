using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using Ollo.Audio;
using Ollo.Summaries;
using Trax.Core.Decisions;

namespace Ollo.Decisions;

/// <summary>
/// Answers decisions with a chat model, for a setup without a System One decision model (LM Studio on a Mac): the
/// decision chat model (<see cref="OlloOptions.DecisionChatModel"/>) when there is one, else the chat model. Its
/// probabilities are the model's own guesses, not calibrated, so the bars tuned for Nimble mean less here.
/// </summary>
public sealed class ChatModelDecider(ModelClient model, IOptions<OlloOptions> options) : IDecider
{
    public async Task<DecisionResult> Decide(DecisionRequest request, CancellationToken cancellationToken)
    {
        // Room for every answer: a live tick's checks come as one request of up to DecisionBatch.MostPerChatRequest.
        var room = Math.Max(1500, 600 + (80 * request.Questions.Count));
        var (system, user, schema) = (ChatDecisionPrompt.System, ChatDecisionPrompt.User(request), ChatDecisionPrompt.Schema(request));
        var own = Deciders.DecisionChatModel(options.Value);
        // Answered straight away, never thought about first: see ModelClient.Ask's think.
        var answer = own is null
            ? await model.Ask<JsonObject>(system, user, schema, room, think: false, cancellationToken).ConfigureAwait(false)
            : await model.AskOther<JsonObject>(own, system, user, schema, room, think: false, cancellationToken).ConfigureAwait(false);
        var answers = new Dictionary<string, Answer>(StringComparer.Ordinal);
        foreach (var q in request.Questions)
            if (answer[q.Key] is JsonObject a && Read(q, a) is { } read)
                answers[q.Key] = read with { Model = own ?? model.Model };
        return new DecisionResult(answers);
    }

    internal static Answer? Read(Question q, JsonObject a) =>
        q switch
        {
            YesNoQuestion => Number(a["probability"]) is { } p ? new YesNoAnswer(Math.Clamp(p, 0, 1)) : null,
            ChoiceQuestion => a["choice"]?.GetValue<string>() is { } c ? new ChoiceAnswer(c, Math.Clamp(Number(a["confidence"]) ?? 0.5, 0, 1)) : null,
            ScoreQuestion s => Number(a["level"]) is { } l
                ? new ScoreAnswer(Math.Clamp(l, 0, s.Levels.Count - 1), Math.Clamp(Number(a["confidence"]) ?? 0.5, 0, 1))
                : null,
            _ => null,
        };

    private static double? Number(JsonNode? node) => node is JsonValue v && v.TryGetValue<double>(out var d) && double.IsFinite(d) ? d : null;
}
