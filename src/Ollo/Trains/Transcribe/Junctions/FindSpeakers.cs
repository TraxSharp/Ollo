using System.Globalization;
using System.Text.RegularExpressions;
using Ollo.Audio;
using Microsoft.Extensions.Options;
using Trax.Effect.Services.EffectJunction;

namespace Ollo.Trains.Transcribe.Junctions;

/// <summary>
/// Who spoke when: sherpa-onnx's offline diarization, pyannote 3.0 segmentation and CAM++ English embeddings,
/// clustered at <see cref="OlloOptions.ClusterThreshold"/>. It does not know how many people were there, and
/// may find one extra (5 for 4 in one of three benchmark meetings); merging them is the Speaker machine's job.
/// On a page recording, each turn that is mostly on your microphone's channel is labelled "You" (<see cref="YouLabel"/>).
/// </summary>
public partial class FindSpeakers(MeetingPaths paths, IToolRunner tools, IOptions<OlloOptions> options)
    : EffectJunction<MeetingWav, SpeakerTurns>
{
    public override async Task<SpeakerTurns> Run(MeetingWav input)
    {
        var o = options.Value;
        var threads = o.Threads.ToString(CultureInfo.InvariantCulture);
        var result = await tools
            .Run(
                paths.Sherpa("bin", "sherpa-onnx-offline-speaker-diarization"),
                [
                    "--segmentation.pyannote-model="
                        + paths.Stt("sherpa-onnx-pyannote-segmentation-3-0", "model.onnx"),
                    "--embedding.model=" + paths.Stt("3dspeaker_speech_campplus_sv_en_voxceleb_16k.onnx"),
                    "--clustering.cluster-threshold="
                        + o.ClusterThreshold.ToString(CultureInfo.InvariantCulture),
                    "--segmentation.num-threads=" + threads,
                    "--embedding.num-threads=" + threads,
                    input.Path,
                ],
                CancellationToken
            )
            .ConfigureAwait(false);
        Tool.Check(result, "speaker diarization");
        var turns = Parse(result.Output + "\n" + result.Error);
        if (input.Channels is not null)
            turns = await YouLabel.Apply(turns, input.Channels, CancellationToken).ConfigureAwait(false);
        return new SpeakerTurns(input, turns);
    }

    /// <summary>Reads the tool's <c>12.345 -- 17.890 speaker_02</c> lines.</summary>
    public static IReadOnlyList<SpeakerTurn> Parse(string text) =>
        TurnLine
            .Matches(text)
            .Select(m => new SpeakerTurn(
                double.Parse(m.Groups["start"].Value, CultureInfo.InvariantCulture),
                double.Parse(m.Groups["end"].Value, CultureInfo.InvariantCulture),
                m.Groups["speaker"].Value
            ))
            .OrderBy(t => t.Start)
            .ToList();

    [GeneratedRegex(
        @"(?<start>\d+(?:\.\d+)?)\s+--\s+(?<end>\d+(?:\.\d+)?)\s+(?<speaker>speaker_\d+)",
        RegexOptions.ExplicitCapture,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex TurnLine { get; }
}
