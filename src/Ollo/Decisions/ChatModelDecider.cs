using System.Text.Json.Nodes;
using Ollo.Summaries;
using Trax.Core.Decisions;

namespace Ollo.Decisions;

/// <summary>
/// Answers decisions with the chat model, for a setup without a decision model (LM Studio on a Mac). Its probabilities
/// are the model's own guesses, not calibrated, so the bars tuned for Nimble mean less here.
/// </summary>
public sealed class ChatModelDecider(ModelClient model) : IDecider
{
    public async Task<DecisionResult> Decide(DecisionRequest request, CancellationToken cancellationToken)
    {
        // Room for every answer: a live tick's checks come as one request of up to DecisionBatch.MostPerChatRequest.
        var room = Math.Max(1500, 600 + (80 * request.Questions.Count));
        var answer = await model
            .Ask<JsonObject>(ChatDecisionPrompt.System, ChatDecisionPrompt.User(request), ChatDecisionPrompt.Schema(request), room, cancellationToken)
            .ConfigureAwait(false);
        var answers = new Dictionary<string, Answer>(StringComparer.Ordinal);
        foreach (var q in request.Questions)
            if (answer[q.Key] is JsonObject a && Read(q, a) is { } read)
                answers[q.Key] = read with { Model = model.Model };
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
