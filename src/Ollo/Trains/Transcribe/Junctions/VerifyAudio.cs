using Ollo.Audio;
using Trax.Effect.Services.EffectJunction;

namespace Ollo.Trains.Transcribe.Junctions;

/// <summary>Checks the intake file is still the one the meeting was announced with, before any CPU is spent on it.</summary>
public class VerifyAudio(MeetingPaths paths, AudioHasher hasher)
    : EffectJunction<TranscribeInput, VerifiedAudio>
{
    public override async Task<VerifiedAudio> Run(TranscribeInput input)
    {
        var path = paths.Intake(input.Sha256);
        var actual = await hasher.HashIfPresent(path, CancellationToken).ConfigureAwait(false);
        if (actual is null)
            throw new FileNotFoundException("The meeting's audio is not in intake.", path);
        if (!string.Equals(actual, input.Sha256, StringComparison.Ordinal))
            throw new InvalidDataException(
                $"The audio in intake hashes to {actual}, not the announced {input.Sha256}."
            );
        return new VerifiedAudio(input.Sha256, path, input.YouOnLeft);
    }
}
