using Trax.Core.Decisions;

namespace Ollo.Decisions;

/// <summary>
/// The decider every train is handed: inside a <see cref="DecisionBatch"/> (a live tick's checks, run together) it
/// hands the question to the batch, which asks the model for all of them at once; anywhere else it asks
/// <paramref name="inner"/> (Nimble, or the chat model) straight away.
/// </summary>
public sealed class BatchingDecider(IDecider inner) : IDecider, IVetsQuestions
{
    public IDecider Inner => inner;

    public Task<DecisionResult> Decide(DecisionRequest request, CancellationToken cancellationToken) =>
        DecisionBatch.Active is { } batch ? batch.Ask(request, cancellationToken) : inner.Decide(request, cancellationToken);

    public IEnumerable<string> Problems(DeclaredQuestions declared) => inner is IVetsQuestions vets ? vets.Problems(declared) : [];
}
