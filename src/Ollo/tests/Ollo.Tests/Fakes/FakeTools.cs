using System.Collections.Concurrent;
using Ollo.Audio;

namespace Ollo.Tests.Fakes;

/// <summary>
/// Stands in for ffmpeg, ffprobe and sherpa-onnx: a 60-second recording with two speakers, and one line of words
/// per chunk it is asked to decode.
/// </summary>
public sealed class FakeTools : IToolRunner
{
    public ConcurrentQueue<string> Calls { get; } = new();

    public bool FailDiarization { get; set; }

    /// <summary>What every decoded chunk says, before "in &lt;chunk&gt;.wav".</summary>
    public string Words { get; set; } = "words";

    public async Task<ToolResult> Run(string file, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        var name = Path.GetFileName(file);
        Calls.Enqueue(name);
        if (string.Equals(name, "ffmpeg", StringComparison.Ordinal) && arguments.Any(a => a.EndsWith("left.pcm", StringComparison.Ordinal)))
            await WriteChannels(arguments, cancellationToken).ConfigureAwait(false);
        return name switch
            {
                "ffprobe" => new ToolResult(0, "60.000000\n", ""),
                "sherpa-onnx-offline-speaker-diarization" when FailDiarization =>
                    new ToolResult(1, "", "model not found"),
                "sherpa-onnx-offline-speaker-diarization" => new ToolResult(
                    0,
                    "Started\n0.000 -- 20.000 speaker_01\n20.500 -- 59.000 speaker_00\n",
                    ""
                ),
                "sherpa-onnx-offline" => new ToolResult(
                    0,
                    "",
                    string.Concat(
                        arguments
                            .Where(a => a.EndsWith(".wav", StringComparison.Ordinal))
                            .Select(a => $"{a}\n{{\"lang\": \"\", \"text\": \" {Words} in {Path.GetFileName(a)}\"}}\n")
                    )
                ),
                _ => new ToolResult(0, "", ""),
            };
    }

    /// <summary>
    /// A page recording's channels: the first 20 s (speaker_01's turn) loud on the left, your microphone, and the rest
    /// loud on the right, the call.
    /// </summary>
    private static async Task WriteChannels(IReadOnlyList<string> arguments, CancellationToken ct)
    {
        var left = arguments.First(a => a.EndsWith("left.pcm", StringComparison.Ordinal));
        var right = arguments.First(a => a.EndsWith("right.pcm", StringComparison.Ordinal));
        await File.WriteAllBytesAsync(left, Tone(60, loudUntil: 20, loudAfter: double.MaxValue), ct).ConfigureAwait(false);
        await File.WriteAllBytesAsync(right, Tone(60, loudUntil: 0, loudAfter: 20), ct).ConfigureAwait(false);
    }

    public static byte[] Tone(double seconds, double loudUntil, double loudAfter)
    {
        var samples = (int)(seconds * 16000);
        var bytes = new byte[samples * 2];
        for (var i = 0; i < samples; i++)
        {
            var t = i / 16000.0;
            var amplitude = t < loudUntil || t >= loudAfter ? 8000 : 40;
            var value = (short)(amplitude * Math.Sin(2 * Math.PI * 220 * t));
            bytes[2 * i] = (byte)value;
            bytes[2 * i + 1] = (byte)(value >> 8);
        }
        return bytes;
    }
}
