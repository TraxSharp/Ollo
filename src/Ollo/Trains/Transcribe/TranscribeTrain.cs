using Ollo.Trains.Transcribe.Junctions;
using Trax.Core.Functional;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Transcribe;

/// <summary>
/// Turns one recording into a speaker-labelled transcript, on the app's CPU: check the file is the one announced,
/// convert it to 16 kHz mono, find who spoke when (pyannote segmentation + CAM++), then decode each turn with
/// Parakeet TDT 0.6B v3 in chunks of at most 30 s, a few at a time.
/// </summary>
/// <remarks>
/// <para>
/// Invoked by the Meeting machine's <c>Transcribing</c> state, never by a caller, so it carries no
/// <c>[TraxAuthorize]</c> and is not on the schema. Every junction is an <c>EffectJunction</c> (leaving the state
/// cancels the run between junctions, and the tool runner kills a running tool) and safe to repeat: each writes only
/// under the meeting's own work folder and transcript files.
/// </para>
/// <para>
/// Benchmarked on a 38.9-minute, 4-speaker AMI meeting: 4.6 minutes in all, 24.5% WER, 2.3 GB peak (README).
/// </para>
/// </remarks>
public class TranscribeTrain : ServiceTrain<TranscribeInput, TranscribeOutput>, ITranscribeTrain
{
    protected override Task<Either<Exception, TranscribeOutput>> Junctions() =>
        Chain<VerifyAudio>()
            .Chain<ConvertToWav>()
            .Chain<FindSpeakers>()
            .Chain<DecodeWords>()
            .Chain<WriteTranscript>()
            .Resolve();
}
