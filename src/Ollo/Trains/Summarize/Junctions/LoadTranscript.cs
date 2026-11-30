using System.Globalization;
using System.Text;
using System.Text.Json;
using Ollo.Audio;
using Ollo.Catalog;
using Ollo.Summaries;
using Ollo.Trains.Transcribe;
using Microsoft.Extensions.Options;
using Trax.Effect.Services.EffectJunction;

namespace Ollo.Trains.Summarize.Junctions;

/// <summary>Reads the transcript and the meeting's entry (your title and notes help the model), and cuts it into parts.</summary>
public class LoadTranscript(MeetingPaths paths, MeetingCatalog catalog, IOptions<OlloOptions> options)
    : EffectJunction<SummarizeInput, TranscriptForModel>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true };

    public override async Task<TranscriptForModel> Run(SummarizeInput input)
    {
        var path = paths.TranscriptJson(input.Sha256);
        var stream = File.OpenRead(path);
        List<TranscriptLine> lines;
        await using (stream.ConfigureAwait(false))
            lines = await JsonSerializer.DeserializeAsync<List<TranscriptLine>>(stream, Json, CancellationToken).ConfigureAwait(false) ?? [];

        var entry = await catalog.EntryOfMeeting(input.Sha256, CancellationToken).ConfigureAwait(false);
        var about = new StringBuilder();
        about.Append("Meeting: ").Append(entry?.Title ?? Path.GetFileNameWithoutExtension(input.FileName));
        if (DateTimeOffset.TryParse(entry?.RecordedAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at))
            about.Append("\nRecorded: ").Append(at.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture));
        if (!string.IsNullOrWhiteSpace(entry?.Notes))
            about.Append("\nThe recorder's own notes on it: ").Append(entry.Notes.Trim());

        // No words (a recording of silence) is no parts: AskModel then writes that, without asking the model.
        var used = (await catalog.Timeline(CancellationToken).ConfigureAwait(false))
            .Meetings.SelectMany(m => m.Tags)
            .GroupBy(t => t.ToLowerInvariant(), StringComparer.Ordinal)
            .OrderByDescending(g => g.Count())
            .Take(60)
            .Select(g => g.Key)
            .ToList();
        if (used.Count > 0)
            about.Append("\nExisting tags: ").AppendJoin(", ", used);

        var turns = NotesPrompt.Turns(lines);
        return new TranscriptForModel(input.Sha256, about.ToString(), NotesPrompt.Parts(turns, options.Value.SummaryPartChars));
    }
}
