using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ollo.Audio;
using Ollo.Catalog;
using Ollo.Machines;
using Ollo.Obsidian;
using Ollo.Summaries;
using Ollo.Trains.Commands;
using Ollo.Trains.Transcribe;
using Microsoft.Extensions.Options;
using Trax.Effect.Services.EffectJunction;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Notes.Junctions;

/// <summary>
/// Renders each transcribed meeting's note and offers it when its text changed. A meeting whose inputs are as they
/// were the last time (<see cref="NoteFingerprints"/>) is not read or rendered again. One whose summary or transcript
/// does not parse is left as it is in the vault, logged, and does not stop the others.
/// </summary>
public class OfferChangedNotes(
    IMachineInstances instances,
    MeetingCatalog catalog,
    MeetingPaths paths,
    IOptions<OlloOptions> options,
    TimeProvider clock,
    ILogger<OfferChangedNotes> log
) : EffectJunction<ExportNotesInput, ExportNotesOutput>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = false,
        RespectRequiredConstructorParameters = false,
    };

    private static readonly HashSet<string> WithTranscript = new(StringComparer.Ordinal)
    {
        nameof(MeetingState.Transcribed),
        nameof(MeetingState.Summarizing),
        nameof(MeetingState.Summarized),
        nameof(MeetingState.SummarizeFailed),
    };

    public override async Task<ExportNotesOutput> Run(ExportNotesInput input)
    {
        var view = await catalog.Timeline(CancellationToken).ConfigureAwait(false);
        var notes = (await catalog.Notes(CancellationToken).ConfigureAwait(false))
            .GroupBy(n => n.Note.Sha256, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var corrections = await catalog.Corrections(CancellationToken).ConfigureAwait(false);
        // Everything every note in this run is written with.
        var run = (
            Zone: Zones.Of(options.Value),
            Corrector: new Corrector(corrections.Rules),
            Corrections: JsonSerializer.Serialize(corrections.Rules, Json),
            Projects: (IReadOnlyDictionary<string, string>)view.Projects.ToDictionary(p => p.Key, p => p.Name, StringComparer.Ordinal)
        );

        var offered = 0;
        var meetings = view.Meetings.Where(m => WithTranscript.Contains(m.State)).ToList();
        var fileNames = NoteWriter.FileNames(meetings, run.Zone);
        foreach (var m in meetings)
        {
            notes.TryGetValue(m.Sha256, out var last);
            // A discarded meeting's note is on its way out of the vault: never offered again.
            if (last is not null && last.State is nameof(NoteState.Withdrawn) or nameof(NoteState.Gone))
                continue;
            try
            {
                if (await Offer(m, last?.Note, fileNames[m.Sha256], run).ConfigureAwait(false))
                    offered++;
            }
            catch (JsonException e)
            {
                log.LogWarning(e, "The note of meeting {Sha} was not written: its summary or transcript does not parse", m.Sha256[..8]);
            }
        }

        if (offered > 0)
            await File
                .WriteAllTextAsync(paths.NotesOutbox, clock.GetUtcNow().Ticks.ToString(CultureInfo.InvariantCulture), CancellationToken)
                .ConfigureAwait(false);
        return new ExportNotesOutput { Offered = offered };
    }

    /// <summary>Writes and offers the meeting's note when it changed; true when it was offered.</summary>
    private async Task<bool> Offer(
        TimelineMeeting m,
        NoteContext? last,
        string fileName,
        (TimeZoneInfo Zone, Corrector Corrector, string Corrections, IReadOnlyDictionary<string, string> Projects) run
    )
    {
        var path = paths.Note(m.Sha256);
        var projectName = m.ProjectKey is { } key && run.Projects.TryGetValue(key, out var name) ? name : null;
        var fingerprint = NoteFingerprints.Of(m, projectName, fileName, paths.Summary(m.Sha256), paths.TranscriptJson(m.Sha256), run.Corrections, run.Zone.Id);
        var sameName = last is not null && string.Equals(last.FileName, fileName, StringComparison.Ordinal);
        if (sameName && NoteFingerprints.Unchanged(path, fingerprint, last?.Hash))
            return false;

        var source = new NoteSource(
            m,
            projectName,
            run.Corrector.Fix(await Read<MeetingSummary>(paths.Summary(m.Sha256)).ConfigureAwait(false)),
            run.Corrector.Fix(await Read<List<TranscriptLine>>(paths.TranscriptJson(m.Sha256)).ConfigureAwait(false) ?? [])
        );
        var text = NoteWriter.Render(source, run.Zone);
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        NoteFingerprints.Record(path, fingerprint, hash);
        if (sameName && string.Equals(last?.Hash, hash, StringComparison.Ordinal))
            return false;

        Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
        await File.WriteAllTextAsync(path + ".tmp", text, CancellationToken).ConfigureAwait(false);
        File.Move(path + ".tmp", path, overwrite: true);

        if (last is null)
            await instances
                .Start<NoteMachine>(NoteMachine.KeyFor(m.Sha256), NoteMachine.ContextFor(m.Sha256, 1, hash, fileName), CancellationToken)
                .ConfigureAwait(false);
        else
            await Advance
                .Fire<NoteMachine>(
                    instances,
                    NoteMachine.KeyFor(m.Sha256),
                    nameof(NoteTrigger.Offer),
                    Advance.Input(new NoteOfferInput { Version = last.Version + 1, Hash = hash, FileName = fileName }),
                    CancellationToken
                )
                .ConfigureAwait(false);
        return true;
    }

    /// <summary>The file, or null when there is none; throws <see cref="JsonException"/> when it does not parse.</summary>
    private async Task<T?> Read<T>(string path)
        where T : class
    {
        if (!File.Exists(path))
            return null;
        var stream = File.OpenRead(path);
        await using (stream.ConfigureAwait(false))
            return await JsonSerializer.DeserializeAsync<T>(stream, Json, CancellationToken).ConfigureAwait(false);
    }
}
