using System.Collections.Concurrent;
using Trax.Core.Decisions;

namespace Ollo.Tests.Eval;

/// <summary>
/// The decider the evaluation's trains are handed: Ollo's own (a <c>BatchingDecider</c> around the model's), with each
/// train's answers kept under the check it was asked for (<see cref="Check"/>, set on the check's own flow), before the
/// train routes on them. Inside a batch the answers it sees are the train's own, already taken apart from the merged
/// request.
/// </summary>
public sealed class EvalTap(IDecider inner, ConcurrentDictionary<string, object> seen) : IDecider, IVetsQuestions
{
    /// <summary>The check the current flow runs.</summary>
    public static AsyncLocal<string?> Check { get; } = new();

    public async Task<DecisionResult> Decide(DecisionRequest request, CancellationToken cancellationToken)
    {
        var id = Check.Value;
        try
        {
            var result = await inner.Decide(request, cancellationToken).ConfigureAwait(false);
            if (id is not null)
                seen[id] = result;
            return result;
        }
        catch (Exception e) when (id is not null)
        {
            seen[id] = e;
            throw;
        }
    }

    public IEnumerable<string> Problems(DeclaredQuestions declared) => inner is IVetsQuestions vets ? vets.Problems(declared) : [];
}
