using Ollo.Context;
using Trax.Core.Functional;
using Trax.Effect.Services.EffectJunction;

namespace Ollo.Trains.Summarize.Junctions;

/// <summary>
/// Notes the issues and pull requests the meeting named (<see cref="MeetingReferences"/>), without a model: by the
/// repositories the context sources know when one is set up, and any written in full either way. Nothing is looked up
/// and nothing leaves the machine, so a Keep-local project's meetings are read too; the references stay in the summary.
/// </summary>
public class SpotReferences(ContextSources sources, ILogger<SpotReferences> log) : EffectJunction<Review, Unit>
{
    public override async Task<Unit> Run(Review input)
    {
        var names = RepositoryNames.None;
        if (sources.Any)
        {
            try
            {
                names = await sources.Names(CancellationToken).ConfigureAwait(false);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // Without the names, only references written in full are found; the summary goes on.
                log.LogWarning(e, "The context sources' repositories couldn't be read for meeting {Sha}", input.Sha256[..8]);
            }
        }
        input.References = MeetingReferences.Find(input.Turns, names);
        return Unit.Default;
    }
}
