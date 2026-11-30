using System.Text.Json;
using Ollo.Audio;
using Ollo.Auth;
using Ollo.Trains.Transcribe;
using Trax.Core.Functional;
using Trax.Core.Junction;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Library;

public class ReadTranscript(MeetingPaths paths, Catalog.MeetingCatalog catalog) : Junction<TranscriptInput, TranscriptView>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    private static readonly TranscriptView NotReady = new() { Ready = false, Lines = [] };

    public override async Task<TranscriptView> Run(TranscriptInput input)
    {
        if (!MeetingPaths.IsSha256(input.Sha256))
            return NotReady;
        var path = paths.TranscriptJson(input.Sha256);
        if (!File.Exists(path))
            return NotReady;
        var stream = File.OpenRead(path);
        await using (stream.ConfigureAwait(false))
        {
            var lines =
                await JsonSerializer
                    .DeserializeAsync<List<TranscriptLine>>(stream, Json, CancellationToken)
                    .ConfigureAwait(false) ?? [];
            var corrector = await catalog.Corrector(CancellationToken).ConfigureAwait(false);
            return new TranscriptView
            {
                Ready = true,
                Lines = corrector.Fix(lines)
                    .Select(l => new TranscriptLineView
                    {
                        Start = l.Start,
                        End = l.End,
                        Speaker = l.Speaker,
                        Text = l.Text,
                    })
                    .ToList(),
            };
        }
    }
}
