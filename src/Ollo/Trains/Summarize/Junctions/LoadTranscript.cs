using System.Globalization;
using System.Text;
using System.Text.Json;
using Ollo.Audio;
using Ollo.Catalog;
using Ollo.Cloud;
using Ollo.Summaries;
using Ollo.Trains.Transcribe;
using Microsoft.Extensions.Options;
using Trax.Effect.Services.EffectJunction;

namespace Ollo.Trains.Summarize.Junctions;

/// <summary>Reads the transcript and the meeting's entry (your title and notes help the model), and cuts it into parts.</summary>
public class LoadTranscript(MeetingPaths paths, MeetingCatalog catalog, ModelPlace place, IOptions<OlloOptions> options)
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
        // From here on, this run's requests go to the cloud model only if the meeting's project doesn't keep it local.
        var route = await place.For(catalog, entry?.ProjectKey, CancellationToken).ConfigureAwait(false);
        var about = new StringBuilder();
        about.Append("Meeting: ").Append(entry?.Title ?? Path.GetFileNameWithoutExtension(input.FileName));
        if (DateTimeOffset.TryParse(entry?.RecordedAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at))
            about.Append("\nRecorded: ").Append(at.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture));
        if (!string.IsNullOrWhiteSpace(entry?.Notes))
            about.Append("\nThe recorder's own notes on it: ").Append(entry.Notes.Trim());

        if (entry?.Marks is { Length: > 0 } marks)
        {
            about.Append("\nThe recorder's notes at moments in the meeting (use them, and keep any links):");
            foreach (var m in marks)
            {
                about.Append(CultureInfo.InvariantCulture, $"\n[{m.Stamp()}] {m.Text.Replace('\n', ' ')}");
            }
        }

        // No words (a recording of silence) is no parts: AskModel then writes that, without asking the model.
        var timeline = await catalog.Timeline(CancellationToken).ConfigureAwait(false);
        // Asked of the cloud model, a Keep-local project's meetings lend no tags (their tags come from their words).
        var kept = route == ModelRoute.Local ? new HashSet<string>(StringComparer.Ordinal) : timeline.Projects.Where(p => p.KeepLocal).Select(p => p.Key).ToHashSet(StringComparer.Ordinal);
        var used = timeline
            .Meetings.Where(m => m.ProjectKey is null || !kept.Contains(m.ProjectKey))
            .SelectMany(m => m.Tags)
            .GroupBy(t => t.ToLowerInvariant(), StringComparer.Ordinal)
            .OrderByDescending(g => g.Count())
            .Take(60)
            .Select(g => g.Key)
            .ToList();
        if (used.Count > 0)
            about.Append("\nExisting tags: ").AppendJoin(", ", used);

        // Corrected before the model reads them, and the corrected spellings named, so the notes spell them right too.
        var corrector = await catalog.Corrector(CancellationToken).ConfigureAwait(false);
        lines = [.. corrector.Fix(lines)];
        var terms = corrector.Rules.Select(r => r.To).Where(t => t.Length > 0).Distinct(StringComparer.Ordinal).Take(60).ToList();
        // A Keep-local project's name isn't sent to the cloud model with another meeting.
        var projects = timeline.Projects.Where(p => route == ModelRoute.Local || !p.KeepLocal).Select(p => p.Name);
        terms = [.. terms.Concat(projects).Distinct(StringComparer.OrdinalIgnoreCase).Take(80)];
        if (terms.Count > 0)
            about.Append("\nNames and terms spelled this way: ").AppendJoin(", ", terms);

        // Speakers you named are named for the model too, so the action items' owners come back as names.
        if (entry?.SpeakerNames is { Length: > 0 } names)
            lines = lines.Select(l => l with { Speaker = Machines.SpeakerName.For(names, l.Speaker) }).ToList();
        var turns = NotesPrompt.Turns(lines);
        var parts = NotesPrompt.Parts(turns.Select(t => t.Line).ToList(), options.Value.SummaryPartChars);
        return new TranscriptForModel(input.Sha256, about.ToString(), parts, turns, await TypeOf(entry, timeline).ConfigureAwait(false));
    }

    /// <summary>The meeting's type: its own, else its project's, else General.</summary>
    private async Task<Machines.MeetingType> TypeOf(Machines.EntryContext? entry, TimelineView timeline)
    {
        var project = timeline.Projects.FirstOrDefault(p => string.Equals(p.Key, entry?.ProjectKey, StringComparison.Ordinal));
        var custom = await catalog.MeetingTypes(CancellationToken).ConfigureAwait(false);
        return MeetingTypes.Of(entry?.MeetingType, project?.MeetingType, custom);
    }
}
