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
                if (await Offer(m, last, fileNames[m.Sha256], run).ConfigureAwait(false))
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

    /// <summary>
    /// Writes and offers the meeting's note when it changed; true when it was offered. An offered version whose file
    /// is gone (a fetch of the version before deleted it) is written again, and counts as offered.
    /// </summary>
    private async Task<bool> Offer(
        TimelineMeeting m,
        NoteRow? last,
        string fileName,
        (TimeZoneInfo Zone, Corrector Corrector, string Corrections, IReadOnlyDictionary<string, string> Projects) run
    )
    {
        var path = paths.Note(m.Sha256);
        var projectName = m.ProjectKey is { } key && run.Projects.TryGetValue(key, out var name) ? name : null;
        var fingerprint = NoteFingerprints.Of(m, projectName, fileName, paths.Summary(m.Sha256), paths.TranscriptJson(m.Sha256), run.Corrections, run.Zone.Id);
        var sameName = last is not null && string.Equals(last.Note.FileName, fileName, StringComparison.Ordinal);
        var lost = last is not null && string.Equals(last.State, nameof(NoteState.Offered), StringComparison.Ordinal) && !File.Exists(path);
        if (sameName && !lost && NoteFingerprints.Unchanged(path, fingerprint, last?.Note.Hash))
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
        var same = sameName && string.Equals(last?.Note.Hash, hash, StringComparison.Ordinal);
        if (same && !lost)
            return false;
        return await NoteGate
            .Run(() => Write(m.Sha256, last?.Note, path, text, same ? null : (hash, fileName)), CancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Writes the note, and offers it as a new version unless <paramref name="offer"/> is null (the version already
    /// offered, written again). False, writing nothing, when the meeting was discarded since this run read it.
    /// </summary>
    private async Task<bool> Write(string sha, NoteContext? last, string path, string text, (string Hash, string FileName)? offer)
    {
        if (await catalog.StateOfMeeting(sha, CancellationToken).ConfigureAwait(false) is not { } state || !WithTranscript.Contains(state))
            return false;
        Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
        await File.WriteAllTextAsync(path + ".tmp", text, CancellationToken).ConfigureAwait(false);
        File.Move(path + ".tmp", path, overwrite: true);
        if (offer is not { } o)
            return true;

        if (last is null)
            await instances
                .Start<NoteMachine>(NoteMachine.KeyFor(sha), NoteMachine.ContextFor(sha, 1, o.Hash, o.FileName), CancellationToken)
                .ConfigureAwait(false);
        else
            await Advance
                .Fire<NoteMachine>(
                    instances,
                    NoteMachine.KeyFor(sha),
                    nameof(NoteTrigger.Offer),
                    Advance.Input(new NoteOfferInput { Version = last.Version + 1, Hash = o.Hash, FileName = o.FileName }),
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
