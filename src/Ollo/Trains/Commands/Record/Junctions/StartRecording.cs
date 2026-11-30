using Trax.Effect.Services.EffectJunction;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Commands.Record.Junctions;

/// <summary>Starts the page recording's meeting, keyed by its hash. A second start of the same audio is a duplicate.</summary>
public class StartRecording(IMachineInstances instances) : EffectJunction<StartRecordingInput, MeetingAnswer>
{
    public override Task<MeetingAnswer> Run(StartRecordingInput input) =>
        Starts.Meeting(
            instances,
            input.FileName,
            input.SizeBytes,
            input.Sha256,
            input.RecordedAt,
            youOnLeft: input.Imported != true,
            CancellationToken
        );
}
