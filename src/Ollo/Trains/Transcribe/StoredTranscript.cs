using System.Text.Json;

namespace Ollo.Trains.Transcribe;

/// <summary>Reads a transcript file the Transcribe train (or an import) wrote; empty when there is none or it does not parse.</summary>
public static class StoredTranscript
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = false,
        RespectRequiredConstructorParameters = false,
    };

    public static async Task<IReadOnlyList<TranscriptLine>> Read(string path, CancellationToken ct)
    {
        if (!File.Exists(path))
            return [];
        try
        {
            var stream = File.OpenRead(path);
            await using (stream.ConfigureAwait(false))
                return await JsonSerializer.DeserializeAsync<List<TranscriptLine>>(stream, Json, ct).ConfigureAwait(false) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
