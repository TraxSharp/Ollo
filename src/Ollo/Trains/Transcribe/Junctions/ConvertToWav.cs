using System.Globalization;
using Ollo.Audio;
using Trax.Effect.Services.EffectJunction;

namespace Ollo.Trains.Transcribe.Junctions;

/// <summary>
/// Converts whatever was recorded (m4a, mp3, wav, the page's ogg…) to 16 kHz mono 16-bit WAV, and reads its length.
/// A page recording's two channels are also kept apart.
/// </summary>
public class ConvertToWav(MeetingPaths paths, IToolRunner tools)
    : EffectJunction<VerifiedAudio, MeetingWav>
{
    public override async Task<MeetingWav> Run(VerifiedAudio input)
    {
        var dir = paths.WorkDir(input.Sha256);
        Directory.CreateDirectory(dir);
        var wav = Path.Combine(dir, "meeting.wav");

        var convert = await tools
            .Run(
                "ffmpeg",
                ["-v", "error", "-y", "-i", input.Path, "-ac", "1", "-ar", "16000", "-c:a", "pcm_s16le", wav],
                CancellationToken
            )
            .ConfigureAwait(false);
        Tool.Check(convert, "ffmpeg");

        var probe = await tools
            .Run(
                "ffprobe",
                ["-v", "error", "-show_entries", "format=duration", "-of", "csv=p=0", wav],
                CancellationToken
            )
            .ConfigureAwait(false);
        Tool.Check(probe, "ffprobe");
        var seconds = double.Parse(probe.Output.Trim(), CultureInfo.InvariantCulture);
        if (!input.YouOnLeft)
            return new MeetingWav(input.Sha256, wav, seconds);

        // The page's recordings keep you and the call on separate channels; each is kept apart, at the same rate as
        // the mono mix, so a turn's time reads the same in all three.
        var channels = new ChannelPcm(Path.Combine(dir, "left.pcm"), Path.Combine(dir, "right.pcm"));
        var split = await tools
            .Run(
                "ffmpeg",
                [
                    "-v", "error", "-y", "-i", input.Path,
                    "-filter_complex", "[0:a]channelsplit=channel_layout=stereo[l][r]",
                    "-map", "[l]", "-ar", "16000", "-f", "s16le", "-c:a", "pcm_s16le", channels.Left,
                    "-map", "[r]", "-ar", "16000", "-f", "s16le", "-c:a", "pcm_s16le", channels.Right,
                ],
                CancellationToken
            )
            .ConfigureAwait(false);
        Tool.Check(split, "ffmpeg (channels)");
        return new MeetingWav(input.Sha256, wav, seconds, channels);
    }
}
