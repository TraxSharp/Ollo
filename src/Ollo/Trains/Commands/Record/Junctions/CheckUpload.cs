using Ollo.Audio;
using Trax.Effect.Services.EffectJunction;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Commands.Record.Junctions;

/// <summary>Hashes the uploaded file and fires <c>Arrived</c> only when it matches the hash it was started with.</summary>
public class CheckUpload(IMachineInstances instances, MeetingPaths paths, AudioHasher hasher, SpeechTools tools)
    : EffectJunction<RecordingUploadedInput, MeetingAnswer>
{
    public override Task<MeetingAnswer> Run(RecordingUploadedInput input) =>
        Arrivals.Check(instances, paths, hasher, tools, input.Sha256, CancellationToken);
}
