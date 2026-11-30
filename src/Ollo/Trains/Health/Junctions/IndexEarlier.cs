using System.Text.Json;
using Ollo.Audio;
using Ollo.Catalog;
using Ollo.Index;
using Ollo.Machines;
using Ollo.Summaries;
using Ollo.Trains.Transcribe;
using Trax.Effect.Services.EffectJunction;

namespace Ollo.Trains.Health.Junctions;

/// <summary>
/// Builds the search index of one summarized meeting that has none (summarized before search, or by another embedding
/// model), while the model is free. One a tick, so a backlog never holds the model for long.
/// </summary>
public class IndexEarlier(MeetingCatalog catalog, MeetingPaths paths, MeetingIndexer indexer, ILogger<IndexEarlier> log)
    : EffectJunction<HealthOutput, HealthOutput>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { RespectNullableAnnotations = false, RespectRequiredConstructorParameters = false };

    public override async Task<HealthOutput> Run(HealthOutput input)
    {
        if (indexer.Model is null || !string.Equals(input.Model, nameof(ModelLinkState.Available), StringComparison.Ordinal))
            return input;
        var view = await catalog.Timeline(CancellationToken).ConfigureAwait(false);
        foreach (var m in view.Meetings.Where(m => string.Equals(m.State, nameof(MeetingState.Summarized), StringComparison.Ordinal)))
        {
            if (await MeetingIndex.Read(paths.Index(m.Sha256), indexer.Model, CancellationToken).ConfigureAwait(false) is not null)
                continue;
            if (!File.Exists(paths.TranscriptJson(m.Sha256)))
                continue;
            try
            {
                await indexer.Build(m.Sha256, await Turns(m).ConfigureAwait(false), (await Stored.Read(paths.Summary(m.Sha256), CancellationToken).ConfigureAwait(false))?.Notes, CancellationToken).ConfigureAwait(false);
                return input with { Note = $"{input.Note}; indexed {m.Sha256[..8]}".TrimStart(';', ' ') };
            }
            catch (Exception e) when (e is HttpRequestException or InvalidDataException or JsonException or TaskCanceledException)
            {
                log.LogWarning(e, "Could not index meeting {Sha}", m.Sha256[..8]);
                return input;
            }
        }
        return input;
    }

    private async Task<IReadOnlyList<Turn>> Turns(TimelineMeeting m)
    {
        var stream = File.OpenRead(paths.TranscriptJson(m.Sha256));
        List<TranscriptLine> lines;
        await using (stream.ConfigureAwait(false))
            lines = await JsonSerializer.DeserializeAsync<List<TranscriptLine>>(stream, Json, CancellationToken).ConfigureAwait(false) ?? [];
        var corrector = await catalog.Corrector(CancellationToken).ConfigureAwait(false);
        lines = [.. corrector.Fix(lines).Select(l => l with { Speaker = SpeakerName.For(m.SpeakerNames, l.Speaker) })];
        return NotesPrompt.Turns(lines);
    }
}
