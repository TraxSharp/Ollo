using Ollo.Audio;
using Trax.Effect.Services.EffectJunction;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Commands.Arrived.Junctions;

/// <summary>Hashes the intake file named by the hash and fires <c>Arrived</c> only when the two agree.</summary>
public class CheckAndAdvance(IMachineInstances instances, MeetingPaths paths, AudioHasher hasher, SpeechTools tools)
    : EffectJunction<MeetingArrivedInput, MeetingAnswer>
{
    public override Task<MeetingAnswer> Run(MeetingArrivedInput input) =>
        Arrivals.Check(instances, paths, hasher, tools, input.Sha256, CancellationToken);
}
