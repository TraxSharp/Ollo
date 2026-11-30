using Ollo.Live;
using Ollo.Machines;
using Ollo.Trains.Commands;
using Trax.Effect.Services.EffectJunction;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Live.Junctions;

public class OpenLive(IMachineInstances instances, LiveSessions sessions) : EffectJunction<StartLiveInput, MeetingAnswer>
{
    public override async Task<MeetingAnswer> Run(StartLiveInput input)
    {
        if (LiveIds.Normal(input.Id) is not { } id)
            return MeetingAnswer.Refused("BAD_ID");
        var instance = await instances
            .Start<LiveMachine>(LiveMachine.KeyFor(id), LiveMachine.ContextFor(id), CancellationToken)
            .ConfigureAwait(false);
        if (!string.Equals(instance.State, nameof(LiveState.Live), StringComparison.Ordinal))
            return MeetingAnswer.Refused("ENDED", instance.State);
        sessions.Open(id);
        return new MeetingAnswer { State = instance.State };
    }
}
