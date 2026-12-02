using Ollo.Catalog;
using Ollo.Cloud;
using Ollo.Machines;
using Ollo.Summaries;
using Trax.Effect.Services.EffectJunction;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Health.Junctions;

/// <summary>
/// Asks the model server for its models and moves the link Seen or Missing when that changes its state; with the opt-in
/// cloud model on, also asks the provider now and then whether it answers and takes the key.
/// </summary>
public class CheckModel(IMachineInstances instances, MeetingCatalog catalog, ModelClient model, ModelStatus status, CloudModel cloud, CloudStatus cloudStatus, TimeProvider clock)
    : EffectJunction<HealthInput, LinkSeen>
{
    public override async Task<LinkSeen> Run(HealthInput input)
    {
        await instances
            .Start<ModelLinkMachine>(ModelLinkMachine.Key, ModelLinkMachine.ContextFor(model.LocalModel), CancellationToken)
            .ConfigureAwait(false);
        var state = await catalog.StateOfModelLink(CancellationToken).ConfigureAwait(false) ?? nameof(ModelLinkState.Unknown);
        var listed = await model.Listed(CancellationToken).ConfigureAwait(false);
        status.Seen(listed, clock.GetUtcNow());
        if (cloudStatus.Due(clock.GetUtcNow()))
            await cloud.Check(CancellationToken).ConfigureAwait(false);
        // Loaded only while it's needed, an unloaded model is still there: it's loaded for the next summary.
        var up = listed.ContainsKey(model.LocalModel) || listed.Keys.Any(k => k.EndsWith("/" + model.LocalModel, StringComparison.Ordinal))
            || await model.Downloaded(CancellationToken).ConfigureAwait(false);

        var trigger = (up, state) switch
        {
            (true, nameof(ModelLinkState.Unknown) or nameof(ModelLinkState.Unavailable)) => ModelLinkTrigger.Seen,
            (false, not nameof(ModelLinkState.Unavailable)) => ModelLinkTrigger.Missing,
            _ => (ModelLinkTrigger?)null,
        };
        if (trigger is null)
            return new LinkSeen(state);
        var answer = await Commands
            .Advance.Fire<ModelLinkMachine>(instances, ModelLinkMachine.Key, trigger.Value.ToString(), input: null, CancellationToken)
            .ConfigureAwait(false);
        return new LinkSeen(answer.State ?? state);
    }
}
