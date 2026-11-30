using Ollo.Catalog;
using Ollo.Machines;
using Ollo.Summaries;
using Trax.Effect.Services.EffectJunction;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Health.Junctions;

/// <summary>Asks the model server for its models and moves the link Seen or Missing when that changes its state.</summary>
public class CheckModel(IMachineInstances instances, MeetingCatalog catalog, ModelClient model) : EffectJunction<HealthInput, LinkSeen>
{
    public override async Task<LinkSeen> Run(HealthInput input)
    {
        await instances
            .Start<ModelLinkMachine>(ModelLinkMachine.Key, ModelLinkMachine.ContextFor(model.Model), CancellationToken)
            .ConfigureAwait(false);
        var state = await catalog.StateOfModelLink(CancellationToken).ConfigureAwait(false) ?? nameof(ModelLinkState.Unknown);
        var up = await model.HasModel(CancellationToken).ConfigureAwait(false);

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
