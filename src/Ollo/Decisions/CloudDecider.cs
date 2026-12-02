using System.Text.Json.Nodes;
using Ollo.Cloud;
using Trax.Core.Decisions;

namespace Ollo.Decisions;

/// <summary>
/// Answers decisions with the cloud provider's small decision model (Claude Haiku 5.5, GPT-6 Luna…), in the same form
/// the local chat model is asked (<see cref="ChatDecisionPrompt"/>). Its probabilities are the model's own guesses.
/// </summary>
public sealed class CloudDecider(CloudModel cloud) : IDecider
{
    public async Task<DecisionResult> Decide(DecisionRequest request, CancellationToken cancellationToken)
    {
        var room = Math.Max(1500, 600 + (80 * request.Questions.Count));
        var answer = await cloud
            .Ask<JsonObject>(CloudRole.Decision, ChatDecisionPrompt.System, ChatDecisionPrompt.User(request), ChatDecisionPrompt.Schema(request), room, cancellationToken)
            .ConfigureAwait(false);
        var answers = new Dictionary<string, Answer>(StringComparer.Ordinal);
        foreach (var q in request.Questions)
            if (answer[q.Key] is JsonObject a && ChatModelDecider.Read(q, a) is { } read)
                answers[q.Key] = read with { Model = cloud.ModelFor(CloudRole.Decision) };
        return new DecisionResult(answers);
    }
}
