using Trax.Effect.Services.EffectJunction;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Commands.Announce.Junctions;

/// <summary>Starts the meeting keyed by the hash. A second announce of the same audio is refused as a duplicate.</summary>
public class StartMeeting(IMachineInstances instances) : EffectJunction<AnnounceMeetingInput, MeetingAnswer>
{
    public override Task<MeetingAnswer> Run(AnnounceMeetingInput input) =>
        Starts.Meeting(
            instances,
            input.FileName,
            input.SizeBytes,
            input.Sha256,
            input.RecordedAt,
            youOnLeft: false,
            CancellationToken
        );
}
