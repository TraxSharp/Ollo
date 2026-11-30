using Ollo.Live;
using Ollo.Machines;
using Ollo.Trains.Commands;
using Trax.Effect.Services.EffectJunction;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Live.Junctions;

public class CloseLive(IMachineInstances instances, LiveSessions sessions, LiveEngine engine)
    : EffectJunction<EndLiveInput, MeetingAnswer>
{
    public override async Task<MeetingAnswer> Run(EndLiveInput input)
    {
        if (LiveIds.Normal(input.Id) is not { } id)
            return MeetingAnswer.Refused("BAD_ID");
        // The session is ended first, so its last words are decoded even if the machine already timed out.
        if (sessions.Find(id) is { } session)
            engine.Enqueue(session.End());
        return await Advance
            .Fire<LiveMachine>(instances, LiveMachine.KeyFor(id), nameof(LiveTrigger.End), input: null, CancellationToken)
            .ConfigureAwait(false);
    }
}
