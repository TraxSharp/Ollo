using Ollo.Audio;
using Ollo.Live;
using Ollo.Machines;
using Ollo.Trains.Commands;
using Trax.Effect.Services.EffectJunction;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Live.Junctions;

/// <summary>Opens a live session; without the speech models (a Mac that hasn't downloaded them), refuses NO_SPEECH_TOOLS.</summary>
public class OpenLive(IMachineInstances instances, LiveSessions sessions, SpeechTools tools) : EffectJunction<StartLiveInput, MeetingAnswer>
{
    public override async Task<MeetingAnswer> Run(StartLiveInput input)
    {
        if (LiveIds.Normal(input.Id) is not { } id)
            return MeetingAnswer.Refused("BAD_ID");
        if (!tools.LiveReady)
            return MeetingAnswer.Refused("NO_SPEECH_TOOLS");
        var instance = await instances
            .Start<LiveMachine>(LiveMachine.KeyFor(id), LiveMachine.ContextFor(id), CancellationToken)
            .ConfigureAwait(false);
        if (!string.Equals(instance.State, nameof(LiveState.Live), StringComparison.Ordinal))
            return MeetingAnswer.Refused("ENDED", instance.State);
        sessions.Open(id);
        return new MeetingAnswer { State = instance.State };
    }
}
