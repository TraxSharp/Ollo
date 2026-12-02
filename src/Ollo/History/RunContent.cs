using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Ollo.Catalog;
using Ollo.Machines;
using Ollo.Trains.Commands.Discard;
using Trax.Effect.Data.Services.DataContext;
using Trax.Effect.Data.Services.IDataContextFactory;
using Trax.Effect.Enums;
using Trax.StateMachine.Persistence;

namespace Ollo.History;

/// <summary>
/// Clears whatever copies of a meeting's words the database still holds outside the meeting's own record:
/// <list type="bullet">
/// <item>the input and output of every finished run of a train <see cref="RunHistory"/> does not keep, which versions
/// before it kept for every train;</item>
/// <item>a finished invoked run's output, which Trax keeps for the machine that invoked it (a summary's gist), once no
/// meeting waits on it any more, and the queue entry's input it ran from (the meeting's file name);</item>
/// <item>the plain SHA-256 of each decision's state, which older versions recorded (a hash keyed for one run of the app
/// is what is recorded now: Program.cs);</item>
/// <item>a discarded meeting's file name and gist, and its withdrawn note's file name, which meetings discarded before
/// discards cleared them still have, and its entry (title, notes, tags, marks, speaker names, ticks, reviews), which
/// is forgotten (<see cref="DiscardedEntry"/>).</item>
/// </list>
/// Run once when the app starts (<see cref="ForgetOnStart"/>) and before each export of notes, every 20 s.
/// </summary>
public sealed class RunContent(IDataContextProviderFactory trax, IMachineInstances instances, MeetingCatalog catalog, ILogger<RunContent> log)
{
    /// <summary>What a discarded meeting's file name becomes: the field must not be empty.</summary>
    public const string DiscardedFileName = "discarded";

    /// <summary>What a withdrawn note's file name becomes.</summary>
    public const string WithdrawnFileName = "withdrawn.md";

    private const string KeyedHash = "k1:";

    private static readonly TrainState[] Finished = [TrainState.Completed, TrainState.Failed, TrainState.Cancelled];

    public async Task Forget(CancellationToken ct)
    {
        var db = await trax.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            var runs = await ForgetRuns(db, ct).ConfigureAwait(false);
            var queued = await ForgetQueue(db, ct).ConfigureAwait(false);
            var decisions = await db.RecordedDecisions
                .Where(d => d.StateHash != null && !d.StateHash.StartsWith(KeyedHash))
                .ExecuteUpdateAsync(s => s.SetProperty(d => d.StateHash, (string?)null), ct)
                .ConfigureAwait(false);
            var meetings = await ForgetIn(db, MeetingMachine.MachineId, [nameof(MeetingState.Discarded)], DiscardedFileName, ct).ConfigureAwait(false)
                + await ForgetIn(db, NoteMachine.MachineId, [nameof(NoteState.Withdrawn), nameof(NoteState.Gone)], WithdrawnFileName, ct).ConfigureAwait(false);
            foreach (var sha in await catalog.MeetingsIn(MeetingState.Discarded, ct).ConfigureAwait(false))
                if (await DiscardedEntry.Forget(instances, catalog, sha, ct).ConfigureAwait(false))
                    meetings++;
            if (runs + queued + decisions + meetings > 0)
                log.LogInformation(
                    "Cleared meeting content from {Runs} runs, {Queued} queue entries, {Decisions} decisions and {Meetings} discarded meetings",
                    runs, queued, decisions, meetings
                );
        }
    }

    private static async Task<int> ForgetRuns(IDataContext db, CancellationToken ct)
    {
        var kept = RunHistory.Kept;
        var finished = db.Metadatas.Where(m => Finished.Contains(m.TrainState) && !kept.Any(k => m.Name.Contains(k)));
        var parameters = await finished
            .Where(m => m.Input != null || m.Output != null)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.Input, (string?)null).SetProperty(m => m.Output, (string?)null), ct)
            .ConfigureAwait(false);
        var held = db.SnapshotDrafts.Where(d => d.InvokeToken != null).Select(d => d.InvokeToken);
        var invoked = await finished
            .Where(m => EF.Property<string?>(m, "InvokeOutput") != null && !held.Contains(m.ExternalId))
            .ExecuteUpdateAsync(s => s.SetProperty(m => EF.Property<string?>(m, "InvokeOutput"), (string?)null), ct)
            .ConfigureAwait(false);
        return parameters + invoked;
    }

    /// <summary>
    /// The inputs of queue entries a run has finished from and no meeting waits on. Entries from a schedule (health,
    /// export) keep theirs: they hold nothing.
    /// </summary>
    private static Task<int> ForgetQueue(IDataContext db, CancellationToken ct)
    {
        var held = db.SnapshotDrafts.Where(d => d.InvokeToken != null).Select(d => d.InvokeToken);
        return db.WorkQueues
            .Where(w =>
                w.Input != null
                && w.ManifestId == null
                && w.Status != WorkQueueStatus.Queued
                && w.Metadata != null
                && Finished.Contains(w.Metadata.TrainState)
                && !held.Contains(w.ExternalId)
            )
            .ExecuteUpdateAsync(s => s.SetProperty(w => w.Input, (string?)null), ct);
    }

    /// <summary>Gives every record of <paramref name="machine"/> in one of <paramref name="states"/> no gist and the file name <paramref name="fileName"/>.</summary>
    private static async Task<int> ForgetIn(IDataContext db, string machine, string[] states, string fileName, CancellationToken ct)
    {
        var rows = await db.SnapshotDrafts.AsNoTracking()
            .Where(d => d.Machine == machine && d.OwnerKind == SnapshotOwnerKind.System && states.Contains(d.State))
            .Select(d => new { d.RowId, d.Context, d.ConcurrencyToken })
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var cleared = 0;
        foreach (var row in rows)
        {
            if (JsonNode.Parse(row.Context) is not JsonObject context || Forgotten(context, fileName))
                continue;
            context.Remove("gist");
            context["fileName"] = fileName;
            var text = context.ToJsonString();
            // Guarded on the token, as Trax's own writes are: a row that changed since it was read is left for next time.
            cleared += await db.SnapshotDrafts
                .Where(d => d.RowId == row.RowId && d.ConcurrencyToken == row.ConcurrencyToken)
                .ExecuteUpdateAsync(s => s.SetProperty(d => d.Context, text).SetProperty(d => d.ConcurrencyToken, Guid.NewGuid()), ct)
                .ConfigureAwait(false);
        }
        return cleared;
    }

    private static bool Forgotten(JsonObject context, string fileName) =>
        context["gist"] is null
        && context["fileName"] is JsonValue name
        && name.TryGetValue<string>(out var value)
        && string.Equals(value, fileName, StringComparison.Ordinal);
}
