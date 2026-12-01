using System.Text.Json;
using Ollo.Audio;
using Ollo.Summaries;
using Ollo.Trains.Transcribe;
using Trax.Effect.Services.EffectJunction;

namespace Ollo.Trains.Restore.Junctions;

/// <summary>The restored transcript (and summary, when the note had one) read back; a missing or broken one fails the restore.</summary>
public class CheckRestored(MeetingPaths paths) : EffectJunction<RestoreMeetingInput, RestoreMeetingOutput>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    public override async Task<RestoreMeetingOutput> Run(RestoreMeetingInput input)
    {
        var path = paths.TranscriptJson(input.Sha256);
        if (!File.Exists(path))
            throw new InvalidOperationException("The restored meeting has no transcript.");
        var stream = File.OpenRead(path);
        List<TranscriptLine>? lines;
        await using (stream.ConfigureAwait(false))
            lines = await JsonSerializer.DeserializeAsync<List<TranscriptLine>>(stream, Json, CancellationToken).ConfigureAwait(false);
        if (input.Summary && await Stored.Read(paths.Summary(input.Sha256), CancellationToken).ConfigureAwait(false) is null)
            throw new InvalidOperationException("The restored meeting's summary doesn't read.");
        return new RestoreMeetingOutput { Lines = lines?.Count ?? 0 };
    }
}
