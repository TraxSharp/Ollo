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
using Ollo.Trains.Library;
using Ollo.Trains.Transcribe.Junctions;
using Microsoft.Extensions.Options;
using Trax.Effect.Services.EffectJunction;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Notes.Junctions;

/// <summary>
/// Checks the copied note's hash and reads it whole (<see cref="NoteImport"/>); writes its transcript and summary as
/// Transcribe and Summarize would; starts the meeting and moves it straight to Summarized (or Transcribed, when the
/// note has no summary yet); files it with the note's title, date, project, tags, My notes, ticks, notes at moments
/// and archived status, as far as the library allows (<see cref="ImportFiling"/>); and records the note as already in
/// the vault, so the vault's copy isn't written over. Problems: <c>BAD_HASH</c>, <c>NOT_IN_NOTES_IN</c>,
/// <c>HASH_MISMATCH</c>, <c>KNOWN</c>, <c>DISCARDED</c> (the meeting was discarded here; nothing is brought back),
/// <c>NOT_A_MEETING_NOTE</c>.
/// </summary>
public class ImportNote(IMachineInstances instances, MeetingCatalog catalog, MeetingPaths paths, AudioHasher hasher, IOptions<OlloOptions> options, TimeProvider clock)
    : EffectJunction<NoteImportedInput, MeetingAnswer>
{
    private const string Model = "imported from your notes";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    public override async Task<MeetingAnswer> Run(NoteImportedInput input)
    {
        if (!MeetingPaths.IsSha256(input.Sha256) || !MeetingPaths.IsSha256(input.Hash))
            return MeetingAnswer.Refused("BAD_HASH");
        var path = paths.NoteEdit(input.Sha256);
        var actual = await hasher.HashIfPresent(path, CancellationToken).ConfigureAwait(false);
        if (actual is null)
            return MeetingAnswer.Refused("NOT_IN_NOTES_IN");
        if (!string.Equals(actual, input.Hash, StringComparison.Ordinal))
            return MeetingAnswer.Refused("HASH_MISMATCH");
        var text = await File.ReadAllTextAsync(path, CancellationToken).ConfigureAwait(false);
        File.Delete(path);

        if (await catalog.StateOfMeeting(input.Sha256, CancellationToken).ConfigureAwait(false) is { } state)
            return MeetingAnswer.Refused(string.Equals(state, nameof(MeetingState.Discarded), StringComparison.Ordinal) ? "DISCARDED" : "KNOWN", state);
        var zone = Zones.Of(options.Value);
        var custom = await catalog.MeetingTypes(CancellationToken).ConfigureAwait(false);
        if (NoteImport.Parse(text, zone, custom) is not { } note || !string.Equals(note.Sha256, input.Sha256, StringComparison.Ordinal))
            return MeetingAnswer.Refused("NOT_A_MEETING_NOTE");

        await WriteFiles(note).ConfigureAwait(false);
        var restored = await Restore(note).ConfigureAwait(false);
        if (restored.Problem is not null)
            return restored;
        // Filed as far as it can be; recorded as delivered whatever filing said, or the export would write a second
        // copy of the note into the vault.
        await FileIt(note).ConfigureAwait(false);
        await Delivered(note.Sha256, note.Notes is null ? nameof(MeetingState.Transcribed) : nameof(MeetingState.Summarized), zone).ConfigureAwait(false);
        return restored;
    }

    private async Task WriteFiles(ImportedNote note)
    {
        await AtomicFile.WriteAllTextAsync(paths.TranscriptJson(note.Sha256), JsonSerializer.Serialize(note.Lines, Json), CancellationToken).ConfigureAwait(false);
        await AtomicFile.WriteAllTextAsync(paths.Transcript(note.Sha256), WriteTranscript.Markdown(note.Lines), CancellationToken).ConfigureAwait(false);
        if (note.Notes is not { } notes)
            return;
        var summary = new MeetingSummary { Notes = notes, Model = Model, Parts = 1, MadeAt = clock.GetUtcNow() };
        await AtomicFile.WriteAllTextAsync(paths.Summary(note.Sha256), JsonSerializer.Serialize(summary, Json), CancellationToken).ConfigureAwait(false);
        await AtomicFile.WriteAllTextAsync(paths.SummaryMarkdown(note.Sha256), Summarize.Junctions.WriteSummary.Markdown(notes), CancellationToken).ConfigureAwait(false);
    }

    /// <summary>The meeting and its entry, started, and the meeting moved to where its note says it is.</summary>
    private async Task<MeetingAnswer> Restore(ImportedNote note)
    {
        var name = (note.Edit.Title ?? "Meeting") + ".md";
        await instances
            .Start<MeetingMachine>(MeetingMachine.KeyFor(note.Sha256), MeetingMachine.ContextFor(name, 0, note.Sha256), CancellationToken)
            .ConfigureAwait(false);
        await Entries
            .Ensure(instances, note.Sha256, CancellationToken, note.Edit.RecordedAt?.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture))
            .ConfigureAwait(false);
        var restore = new RestoreInput
        {
            AudioSeconds = note.AudioSeconds,
            Speakers = note.Lines.Select(l => l.Speaker).Distinct(StringComparer.Ordinal).Count(),
            Chunks = note.Lines.Count,
            Gist = note.Notes?.Gist,
        };
        var trigger = note.Notes is null ? MeetingTrigger.RestoreTranscript : MeetingTrigger.Restore;
        return await Advance.Meeting(instances, note.Sha256, trigger, Advance.Input(restore), CancellationToken).ConfigureAwait(false);
    }

    /// <summary>Filed as the note says: title, date, project, tags, My notes, ticks, notes at moments, meeting type, archived.</summary>
    private async Task FileIt(ImportedNote note)
    {
        var view = await catalog.Timeline(CancellationToken).ConfigureAwait(false);
        var edit = note.Edit;
        var form = await ImportFiling.Of(instances, note.Sha256, edit, view, CancellationToken).ConfigureAwait(false);
        await Edits.Apply(instances, catalog, form, CancellationToken).ConfigureAwait(false);
        var key = EntryMachine.KeyFor(note.Sha256);
        if (edit.Done.Count > 0)
            await Advance.Fire<EntryMachine>(instances, key, nameof(EntryTrigger.SetDone), Advance.Input(new SetDoneInput { Done = [.. edit.Done.Take(EntryLimits.Done)] }), CancellationToken).ConfigureAwait(false);
        // A note past the recording's end (the note's length is rounded, or missing) is kept, at the latest moment saveMarks allows.
        var latest = Marks.MarkBound.Latest(note.AudioSeconds);
        var marks = note.Marks.Take(EntryLimits.Marks).Select(m => m.At > latest ? m with { At = latest } : m).ToArray();
        if (marks.Length > 0)
            await Advance.Fire<EntryMachine>(instances, key, nameof(EntryTrigger.SetMarks), Advance.Input(new SetMarksInput { Marks = marks }), CancellationToken).ConfigureAwait(false);
        if (note.Notes?.Type is { } type)
            await Advance.Fire<EntryMachine>(instances, key, nameof(EntryTrigger.SetType), Advance.Input(new SetTypeInput { Type = type }), CancellationToken).ConfigureAwait(false);
        if (note.Archived)
            await Advance.Fire<EntryMachine>(instances, key, nameof(EntryTrigger.Archive), input: null, CancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The note as the app would write it now, recorded as already in the vault: the vault's copy stays as it is
    /// until the meeting changes here. Only its hash is kept; there is nothing for the Mac to fetch.
    /// </summary>
    private async Task Delivered(string sha, string state, TimeZoneInfo zone)
    {
        var view = await catalog.Timeline(CancellationToken).ConfigureAwait(false);
        if (view.Meetings.FirstOrDefault(m => string.Equals(m.Sha256, sha, StringComparison.Ordinal)) is not { } restoring)
            return;
        // Written as it will be once restored: the Restore train is still checking its files.
        var meeting = restoring with { State = state };
        var corrector = await catalog.Corrector(CancellationToken).ConfigureAwait(false);
        var projects = view.Projects.ToDictionary(p => p.Key, p => p.Name, StringComparer.Ordinal);
        var lines = JsonSerializer.Deserialize<List<Transcribe.TranscriptLine>>(await System.IO.File.ReadAllTextAsync(paths.TranscriptJson(sha), CancellationToken).ConfigureAwait(false), Json) ?? [];
        var source = new NoteSource(
            meeting,
            meeting.ProjectKey is { } k && projects.TryGetValue(k, out var name) ? name : null,
            corrector.Fix(await Stored.Read(paths.Summary(sha), CancellationToken).ConfigureAwait(false)),
            corrector.Fix(lines)
        );
        var text = NoteWriter.Render(source, zone);
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        var withNotes = view.Meetings
            .Where(m =>
                m.State is nameof(MeetingState.Transcribed) or nameof(MeetingState.Summarizing) or nameof(MeetingState.Summarized) or nameof(MeetingState.SummarizeFailed)
                && !string.Equals(m.Sha256, sha, StringComparison.Ordinal))
            .Append(meeting);
        var fileName = NoteWriter.FileNames(withNotes, zone)[sha];
        await instances.Start<NoteMachine>(NoteMachine.KeyFor(sha), NoteMachine.ContextFor(sha, 1, hash, fileName), CancellationToken).ConfigureAwait(false);
        await Advance.Fire<NoteMachine>(instances, NoteMachine.KeyFor(sha), nameof(NoteTrigger.Fetched), input: null, CancellationToken).ConfigureAwait(false);
    }
}
