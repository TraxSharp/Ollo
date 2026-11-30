using System.Globalization;
using System.Text;
using System.Text.Json;
using Ollo.Audio;
using Microsoft.Extensions.Options;
using Trax.Effect.Services.EffectJunction;

namespace Ollo.Trains.Transcribe.Junctions;

/// <summary>
/// Writes the transcript as Markdown (consecutive chunks of one speaker joined into one paragraph) and as JSON (every
/// chunk), named by the hash, then removes the work folder and, unless <see cref="OlloOptions.KeepAudio"/>, the
/// recording itself: from here on everything is made from the transcript. Speakers are numbered by first appearance;
/// "You" keeps its name.
/// </summary>
public class WriteTranscript(MeetingPaths paths, IOptions<OlloOptions> options)
    : EffectJunction<TranscribedLines, TranscribeOutput>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    public override async Task<TranscribeOutput> Run(TranscribedLines input)
    {
        var sha = input.Wav.Sha256;
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        var others = 0;
        foreach (var line in input.Lines)
            if (!names.ContainsKey(line.Speaker))
                names[line.Speaker] = string.Equals(line.Speaker, YouLabel.You, StringComparison.Ordinal)
                    ? YouLabel.You
                    : "Speaker " + (++others).ToString(CultureInfo.InvariantCulture);

        var lines = input.Lines.Select(l => l with { Speaker = names[l.Speaker] }).ToList();
        var md = Markdown(lines);

        var md_path = paths.Transcript(sha);
        Directory.CreateDirectory(Path.GetDirectoryName(md_path) ?? ".");
        await File.WriteAllTextAsync(md_path, md, CancellationToken).ConfigureAwait(false);
        await File.WriteAllTextAsync(
                paths.TranscriptJson(sha),
                JsonSerializer.Serialize(lines, Json),
                CancellationToken
            )
            .ConfigureAwait(false);

        var work = paths.WorkDir(sha);
        if (Directory.Exists(work))
            Directory.Delete(work, recursive: true);
        if (!options.Value.KeepAudio)
            File.Delete(paths.Intake(sha));

        return new TranscribeOutput
        {
            AudioSeconds = Math.Round(input.Wav.Seconds, 1, MidpointRounding.AwayFromZero),
            Speakers = names.Count,
            Chunks = lines.Count,
        };
    }

    public static string Markdown(IReadOnlyList<TranscriptLine> lines)
    {
        var sb = new StringBuilder();
        string? current = null;
        foreach (var line in lines.Where(l => l.Text.Length > 0))
        {
            if (!string.Equals(line.Speaker, current, StringComparison.Ordinal))
            {
                if (current is not null)
                    sb.Append("\n\n");
                sb.Append(CultureInfo.InvariantCulture, $"**{line.Speaker}** [{Clock(line.Start)}] ");
                current = line.Speaker;
            }
            else
            {
                sb.Append(' ');
            }
            sb.Append(line.Text);
        }
        return sb.Append('\n').ToString();
    }

    private static string Clock(double seconds) =>
        TimeSpan.FromSeconds(Math.Floor(seconds)).ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture);
}
