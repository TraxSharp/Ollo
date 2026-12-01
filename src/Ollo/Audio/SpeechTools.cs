using Microsoft.Extensions.Options;

namespace Ollo.Audio;

/// <summary>
/// Whether the Transcribe train has what it runs: sherpa-onnx's two tools and the models under <c>SttRoot</c>, found
/// as <see cref="MeetingPaths"/> names them, and ffmpeg and ffprobe on the PATH, as <see cref="ProcessToolRunner"/>
/// starts them. Always there in the image; on a Mac, only once the app has downloaded them, which you may put off.
/// Looked at when asked (a few file checks), so tools that appear are seen at the next look.
/// </summary>
public sealed class SpeechTools(MeetingPaths paths, IOptions<OlloOptions> options)
{
    private const string Parakeet = "sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8";

    /// <summary>Every file under <c>SttRoot</c> a transcription needs.</summary>
    public IReadOnlyList<string> Files() =>
    [
        paths.Sherpa("bin", "sherpa-onnx-offline"),
        paths.Sherpa("bin", "sherpa-onnx-offline-speaker-diarization"),
        paths.Stt(Parakeet, "encoder.int8.onnx"),
        paths.Stt(Parakeet, "decoder.int8.onnx"),
        paths.Stt(Parakeet, "joiner.int8.onnx"),
        paths.Stt(Parakeet, "tokens.txt"),
        paths.Stt("sherpa-onnx-pyannote-segmentation-3-0", "model.onnx"),
        paths.Stt("3dspeaker_speech_campplus_sv_en_voxceleb_16k.onnx"),
    ];

    /// <summary>What is missing, by name (a file under <c>SttRoot</c>, or ffmpeg or ffprobe); empty when all is here.</summary>
    public IReadOnlyList<string> Missing()
    {
        var root = options.Value.SttRoot;
        var missing = Files().Where(f => !File.Exists(f)).Select(f => Path.GetRelativePath(root, f)).ToList();
        var path = Environment.GetEnvironmentVariable("PATH");
        missing.AddRange(new[] { "ffmpeg", "ffprobe" }.Where(tool => !OnPath(tool, path)));
        return missing;
    }

    public bool Ready => Missing().Count == 0;

    /// <summary>
    /// Live transcription's models are here: Parakeet and Silero's voice activity model, loaded in this process, which
    /// is never asked to open a model file that isn't there.
    /// </summary>
    public bool LiveReady =>
        new[] { "encoder.int8.onnx", "decoder.int8.onnx", "joiner.int8.onnx", "tokens.txt" }.All(f => File.Exists(paths.Stt(Parakeet, f)))
        && File.Exists(paths.Stt("silero_vad.onnx"));

    /// <summary>Whether <paramref name="tool"/> is a file in one of the folders of <paramref name="path"/>.</summary>
    internal static bool OnPath(string tool, string? path) =>
        (path ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Any(dir => File.Exists(Path.Combine(dir, tool)));
}
