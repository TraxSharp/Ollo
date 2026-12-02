using Ollo.Cloud;
using Trax.Core.Decisions;

namespace Ollo.Decisions;

/// <summary>
/// Sends each decision where its scope routes (<see cref="ModelPlace"/>, read when the question is asked): to the cloud's
/// decision model, or to <paramref name="local"/> (the local decision model, or the local chat model). Without a cloud
/// model this is <paramref name="local"/>.
/// </summary>
public sealed class RoutedDecider(IDecider local, ModelPlace place, Func<CloudDecider> cloud) : IDecider, IVetsQuestions
{
    public Task<DecisionResult> Decide(DecisionRequest request, CancellationToken cancellationToken) =>
        place.UsesCloud ? cloud().Decide(request, cancellationToken) : local.Decide(request, cancellationToken);

    public IEnumerable<string> Problems(DeclaredQuestions declared) => local is IVetsQuestions vets ? vets.Problems(declared) : [];
}
