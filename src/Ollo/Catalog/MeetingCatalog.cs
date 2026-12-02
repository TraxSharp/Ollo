using System.Globalization;
using System.Text.Json;
using Ollo.Machines;
using Microsoft.EntityFrameworkCore;
using Trax.Effect.Data.Services.IDataContextFactory;
using Trax.Effect.Enums;
using Trax.StateMachine.Persistence;

namespace Ollo.Catalog;

/// <summary>
/// Reads meetings, their entries and projects for the page. Read-only: every change goes through a machine.
/// </summary>
/// <remarks>
/// Trax has no host read of a system-owned instance yet, so this reads the snapshot table the way the Board sample
/// does, and parses each context with the record its machine declares.
/// </remarks>
public sealed class MeetingCatalog(IDataContextProviderFactory trax)
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = false,
        RespectRequiredConstructorParameters = false,
    };

    private sealed record Row(string Machine, string State, string Context, DateTimeOffset? CreatedAt, DateTimeOffset UpdatedAt);

    public async Task<TimelineView> Timeline(CancellationToken ct)
    {
        var rows = await Rows([MeetingMachine.MachineId, EntryMachine.MachineId, ProjectMachine.MachineId, ModelLinkMachine.MachineId, VaultMachine.MachineId], ct)
            .ConfigureAwait(false);

        var entries = rows.Where(r => string.Equals(r.Machine, EntryMachine.MachineId, StringComparison.Ordinal))
            .Select(r => (r.State, Context: Parse<EntryContext>(r.Context)))
            .GroupBy(e => e.Context.Sha256, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        var meetings = rows.Where(r => string.Equals(r.Machine, MeetingMachine.MachineId, StringComparison.Ordinal))
            .Select(r =>
            {
                var m = Parse<MeetingContext>(r.Context);
                var found = entries.TryGetValue(m.Sha256, out var entry);
                var e = found ? entry.Context : new EntryContext { Sha256 = m.Sha256 };
                return new TimelineMeeting
                {
                    Sha256 = m.Sha256,
                    FileName = m.FileName,
                    State = r.State,
                    AudioSeconds = m.AudioSeconds,
                    Gist = m.Gist,
                    Speakers = m.Speakers,
                    AnnouncedAt = r.CreatedAt ?? r.UpdatedAt,
                    UpdatedAt = r.UpdatedAt,
                    RecordedAt = DateTimeOffset.TryParse(e.RecordedAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at) ? at : null,
                    Title = e.Title,
                    ProjectKey = e.ProjectKey,
                    Tags = e.Tags,
                    Notes = e.Notes,
                    Done = e.Done ?? [],
                    SpeakerNames = e.SpeakerNames ?? [],
                    Marks = e.Marks ?? [],
                    Reviewed = e.Reviewed ?? [],
                    AutoTagged = e.AutoTagged ?? [],
                    MeetingType = e.MeetingType,
                    Archived = found && string.Equals(entry.State, nameof(EntryState.Archived), StringComparison.Ordinal),
                };
            })
            .OrderByDescending(m => m.RecordedAt ?? m.AnnouncedAt)
            .ToList();

        var projects = Projects(rows);

        var model = rows.FirstOrDefault(r => string.Equals(r.Machine, ModelLinkMachine.MachineId, StringComparison.Ordinal))?.State
            ?? nameof(ModelLinkState.Unknown);
        var vault = rows.FirstOrDefault(r => string.Equals(r.Machine, VaultMachine.MachineId, StringComparison.Ordinal));
        return new TimelineView
        {
            Meetings = meetings,
            Projects = projects,
            Model = model,
            Vault = vault is null ? VaultView.Unknown : VaultView.Of(vault.State, Parse<VaultContext>(vault.Context)),
        };
    }

    private static List<ProjectView> Projects(List<Row> rows) =>
        rows.Where(r => string.Equals(r.Machine, ProjectMachine.MachineId, StringComparison.Ordinal))
            .Select(r =>
            {
                var p = Parse<ProjectContext>(r.Context);
                return new ProjectView
                {
                    Key = p.Key,
                    Name = p.Name,
                    MeetingType = p.MeetingType,
                    KeepLocal = p.KeepLocal == true,
                    Archived = string.Equals(r.State, nameof(ProjectState.Archived), StringComparison.Ordinal),
                };
            })
            .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>The meeting's state, or null when there is no meeting for this hash.</summary>
    public async Task<string?> StateOfMeeting(string sha256, CancellationToken ct) =>
        await State(MeetingMachine.MachineId, MeetingMachine.KeyFor(sha256), ct).ConfigureAwait(false);

    /// <summary>The state of the meeting's note (where it is between the app and the vault), or null when it has none.</summary>
    public async Task<string?> StateOfNote(string sha256, CancellationToken ct) =>
        await State(NoteMachine.MachineId, NoteMachine.KeyFor(sha256), ct).ConfigureAwait(false);

    /// <summary>The meeting's state, announced size and length, or null when there is no meeting for this hash.</summary>
    public async Task<MeetingFile?> FileOfMeeting(string sha256, CancellationToken ct)
    {
        var id = MachineInstanceId.For(MeetingMachine.MachineId, MeetingMachine.KeyFor(sha256));
        var db = await trax.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            var row = await db
                .SnapshotDrafts.AsNoTracking()
                .Where(d => d.Machine == MeetingMachine.MachineId && d.OwnerKind == SnapshotOwnerKind.System && d.Id == id)
                .Select(d => new { d.State, d.Context })
                .FirstOrDefaultAsync(ct)
                .ConfigureAwait(false);
            if (row is null)
                return null;
            var meeting = Parse<MeetingContext>(row.Context);
            return new MeetingFile(row.State, meeting.SizeBytes, meeting.FileName, meeting.AudioSeconds);
        }
    }

    /// <summary>Every meeting's note machine: where its Obsidian note is, and which version of it was offered.</summary>
    public async Task<IReadOnlyList<NoteRow>> Notes(CancellationToken ct)
    {
        var db = await trax.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            var rows = await db
                .SnapshotDrafts.AsNoTracking()
                .Where(d => d.Machine == NoteMachine.MachineId && d.OwnerKind == SnapshotOwnerKind.System)
                .Select(d => new { d.State, d.Context })
                .ToListAsync(ct)
                .ConfigureAwait(false);
            return rows.Select(r => new NoteRow(r.State, Parse<NoteContext>(r.Context))).ToList();
        }
    }

    /// <summary>The notes vault's machine: its state and context, or null before the Mac first reported.</summary>
    public async Task<(string State, VaultContext Context)?> Vault(CancellationToken ct)
    {
        var id = MachineInstanceId.For(VaultMachine.MachineId, VaultMachine.Notes);
        var db = await trax.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            var row = await db
                .SnapshotDrafts.AsNoTracking()
                .Where(d => d.Machine == VaultMachine.MachineId && d.OwnerKind == SnapshotOwnerKind.System && d.Id == id)
                .Select(d => new { d.State, d.Context })
                .FirstOrDefaultAsync(ct)
                .ConfigureAwait(false);
            return row is null ? null : (row.State, Parse<VaultContext>(row.Context));
        }
    }

    /// <summary>The correction rules, applied to transcripts and summaries as they're read (none until the page sets some).</summary>
    public async Task<Summaries.Corrector> Corrector(CancellationToken ct) =>
        new((await Corrections(ct).ConfigureAwait(false)).Rules);

    /// <summary>The corrections machine's context: the rules and the dismissed suggestions (empty until the page sets some).</summary>
    public async Task<CorrectionsContext> Corrections(CancellationToken ct)
    {
        var id = MachineInstanceId.For(CorrectionsMachine.MachineId, CorrectionsMachine.Key);
        var db = await trax.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            var context = await db
                .SnapshotDrafts.AsNoTracking()
                .Where(d => d.Machine == CorrectionsMachine.MachineId && d.OwnerKind == SnapshotOwnerKind.System && d.Id == id)
                .Select(d => d.Context)
                .FirstOrDefaultAsync(ct)
                .ConfigureAwait(false);
            return context is null ? new CorrectionsContext() : Parse<CorrectionsContext>(context);
        }
    }

    /// <summary>Your own meeting types (none until the page sets some); the built-in ones are <see cref="Summaries.MeetingTypes.BuiltIn"/>.</summary>
    public async Task<IReadOnlyList<MeetingType>> MeetingTypes(CancellationToken ct)
    {
        var id = MachineInstanceId.For(MeetingTypesMachine.MachineId, MeetingTypesMachine.Key);
        var db = await trax.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            var context = await db
                .SnapshotDrafts.AsNoTracking()
                .Where(d => d.Machine == MeetingTypesMachine.MachineId && d.OwnerKind == SnapshotOwnerKind.System && d.Id == id)
                .Select(d => d.Context)
                .FirstOrDefaultAsync(ct)
                .ConfigureAwait(false);
            return context is null ? [] : Parse<MeetingTypesContext>(context).Types;
        }
    }

    /// <summary>The model link's state, or null before the health train first ran.</summary>
    public async Task<string?> StateOfModelLink(CancellationToken ct) =>
        await State(ModelLinkMachine.MachineId, ModelLinkMachine.Key, ct).ConfigureAwait(false);

    /// <summary>The hashes of the meetings in one state, the longest-waiting first.</summary>
    public async Task<IReadOnlyList<string>> MeetingsIn(MeetingState state, CancellationToken ct)
    {
        var name = state.ToString();
        var db = await trax.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            var rows = await db
                .SnapshotDrafts.AsNoTracking()
                .Where(d => d.Machine == MeetingMachine.MachineId && d.OwnerKind == SnapshotOwnerKind.System && d.State == name)
                .Select(d => new { d.Context, d.UpdatedAt })
                .ToListAsync(ct)
                .ConfigureAwait(false);
            return rows.OrderBy(r => r.UpdatedAt).Select(r => Parse<MeetingContext>(r.Context).Sha256).ToList();
        }
    }

    /// <summary>The meeting's entry (title, notes…), or null when it has none.</summary>
    public async Task<EntryContext?> EntryOfMeeting(string sha256, CancellationToken ct)
    {
        var id = MachineInstanceId.For(EntryMachine.MachineId, EntryMachine.KeyFor(sha256));
        var db = await trax.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            var context = await db
                .SnapshotDrafts.AsNoTracking()
                .Where(d => d.Machine == EntryMachine.MachineId && d.OwnerKind == SnapshotOwnerKind.System && d.Id == id)
                .Select(d => d.Context)
                .FirstOrDefaultAsync(ct)
                .ConfigureAwait(false);
            return context is null ? null : Parse<EntryContext>(context);
        }
    }

    /// <summary>The state of the meeting's entry, or null when it has none.</summary>
    public async Task<string?> StateOfEntry(string sha256, CancellationToken ct) =>
        await State(EntryMachine.MachineId, EntryMachine.KeyFor(sha256), ct).ConfigureAwait(false);

    /// <summary>
    /// Whether the project keeps its meetings off the cloud model (Keep local). No project, or one not found, doesn't.
    /// </summary>
    public async Task<bool> KeepsLocal(string? projectKey, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(projectKey))
            return false;
        var id = MachineInstanceId.For(ProjectMachine.MachineId, ProjectMachine.KeyFor(projectKey));
        var db = await trax.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            var context = await db
                .SnapshotDrafts.AsNoTracking()
                .Where(d => d.Machine == ProjectMachine.MachineId && d.OwnerKind == SnapshotOwnerKind.System && d.Id == id)
                .Select(d => d.Context)
                .FirstOrDefaultAsync(ct)
                .ConfigureAwait(false);
            return context is not null && Parse<ProjectContext>(context).KeepLocal == true;
        }
    }

    /// <summary>Whether the meeting's project keeps its meetings off the cloud model.</summary>
    public async Task<bool> MeetingKeepsLocal(string sha256, CancellationToken ct) =>
        await KeepsLocal((await EntryOfMeeting(sha256, ct).ConfigureAwait(false))?.ProjectKey, ct).ConfigureAwait(false);

    /// <summary>The project's state, or null when there is no such project.</summary>
    public async Task<string?> StateOfProject(string key, CancellationToken ct) =>
        await State(ProjectMachine.MachineId, ProjectMachine.KeyFor(key), ct).ConfigureAwait(false);

    private async Task<string?> State(string machine, MachineKey key, CancellationToken ct)
    {
        var id = MachineInstanceId.For(machine, key);
        var db = await trax.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            return await db
                .SnapshotDrafts.AsNoTracking()
                .Where(d => d.Machine == machine && d.OwnerKind == SnapshotOwnerKind.System && d.Id == id)
                .Select(d => d.State)
                .FirstOrDefaultAsync(ct)
                .ConfigureAwait(false);
        }
    }

    private async Task<List<Row>> Rows(string[] machines, CancellationToken ct)
    {
        var db = await trax.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            return await db
                .SnapshotDrafts.AsNoTracking()
                .Where(d => machines.Contains(d.Machine) && d.OwnerKind == SnapshotOwnerKind.System)
                .Select(d => new Row(d.Machine, d.State, d.Context, d.CreatedAt, d.UpdatedAt))
                .ToListAsync(ct)
                .ConfigureAwait(false);
        }
    }

    private static T Parse<T>(string json)
        where T : new() => JsonSerializer.Deserialize<T>(json, Web) ?? new T();
}
