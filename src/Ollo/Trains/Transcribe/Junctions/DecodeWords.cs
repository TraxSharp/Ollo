using System.Globalization;
using System.Text.Json;
using Ollo.Audio;
using Microsoft.Extensions.Options;
using Trax.Effect.Services.EffectJunction;

namespace Ollo.Trains.Transcribe.Junctions;

/// <summary>
/// The words in each turn: every turn is cut into chunks of at most <see cref="OlloOptions.MaxChunkSeconds"/>,
/// and the chunks are decoded by Parakeet TDT 0.6B v3 (int8) a few per call. One call with every chunk was
/// OOM-killed with 6 GB of memory, since sherpa-onnx pads a call's chunks to the longest.
/// </summary>
public class DecodeWords(MeetingPaths paths, IToolRunner tools, IOptions<OlloOptions> options)
    : EffectJunction<SpeakerTurns, TranscribedLines>
{
    public override async Task<TranscribedLines> Run(SpeakerTurns input)
    {
        var o = options.Value;
        var chunkDir = Path.Combine(paths.WorkDir(input.Wav.Sha256), "chunks");
        Directory.CreateDirectory(chunkDir);

        var chunks = Chunk(input.Turns, o.MaxChunkSeconds);
        var files = new List<string>(chunks.Count);
        for (var k = 0; k < chunks.Count; k++)
        {
            var file = Path.Combine(chunkDir, k.ToString("D5", CultureInfo.InvariantCulture) + ".wav");
            var cut = await tools
                .Run(
                    "ffmpeg",
                    [
                        "-v", "error", "-y",
                        "-ss", chunks[k].Start.ToString("0.###", CultureInfo.InvariantCulture),
                        "-to", chunks[k].End.ToString("0.###", CultureInfo.InvariantCulture),
                        "-i", input.Wav.Path, file,
                    ],
                    CancellationToken
                )
                .ConfigureAwait(false);
            Tool.Check(cut, "ffmpeg");
            files.Add(file);
        }

        var model = paths.Stt("sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8");
        var lines = new List<TranscriptLine>(chunks.Count);
        for (var k = 0; k < chunks.Count; k += o.ChunksPerBatch)
        {
            var batch = files.Skip(k).Take(o.ChunksPerBatch).ToList();
            var result = await tools
                .Run(
                    paths.Sherpa("bin", "sherpa-onnx-offline"),
                    [
                        $"--encoder={model}/encoder.int8.onnx",
                        $"--decoder={model}/decoder.int8.onnx",
                        $"--joiner={model}/joiner.int8.onnx",
                        $"--tokens={model}/tokens.txt",
                        "--model-type=nemo_transducer",
                        "--num-threads=" + o.Threads.ToString(CultureInfo.InvariantCulture),
                        .. batch,
                    ],
                    CancellationToken
                )
                .ConfigureAwait(false);
            Tool.Check(result, "parakeet");
            var texts = Texts(result.Output + "\n" + result.Error);
            for (var j = 0; j < batch.Count; j++)
            {
                var c = chunks[k + j];
                lines.Add(c with { Text = j < texts.Count ? texts[j].Trim() : "" });
            }
        }

        Directory.Delete(chunkDir, recursive: true);
        return new TranscribedLines(input.Wav, lines);
    }

    /// <summary>Each turn as pieces of at most <paramref name="maxSeconds"/>; slivers under 50 ms are dropped.</summary>
    public static IReadOnlyList<TranscriptLine> Chunk(IReadOnlyList<SpeakerTurn> turns, double maxSeconds)
    {
        var chunks = new List<TranscriptLine>();
        foreach (var turn in turns)
            for (var t = turn.Start; t < turn.End - 0.05; t += maxSeconds)
                chunks.Add(new TranscriptLine(t, Math.Min(turn.End, t + maxSeconds), turn.Speaker, ""));
        return chunks;
    }

    /// <summary>sherpa-onnx prints one JSON object per file, in the order given, each on a line of its own.</summary>
    public static IReadOnlyList<string> Texts(string text) =>
        text.Split('\n')
            .Where(l => l.StartsWith("{\"lang\"", StringComparison.Ordinal))
            .Select(l =>
            {
                using var doc = JsonDocument.Parse(l);
                return doc.RootElement.TryGetProperty("text", out var t) ? t.GetString() ?? "" : "";
            })
            .ToList();
}
