using System.Globalization;
using Ollo.Audio;
using Ollo.Catalog;
using Ollo.Machines;
using Ollo.Trains.Commands;
using Trax.Effect.Services.EffectJunction;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Vault.Junctions;

/// <summary>A sync request on the vault, from Sync now or from the sync job's auto-sync.</summary>
internal static class Requests
{
    public static async Task<MeetingAnswer> Fire(
        IMachineInstances instances,
        MeetingCatalog catalog,
        MeetingPaths paths,
        TimeProvider clock,
        bool auto,
        CancellationToken ct
    )
    {
        var vault = await catalog.Vault(ct).ConfigureAwait(false);
        if (auto && vault?.Context.AutoSync == false)
            return MeetingAnswer.Refused("AUTO_SYNC_OFF", vault.Value.State);
        switch (vault?.State)
        {
            case null or nameof(VaultState.NotSetUp):
                return MeetingAnswer.Refused("NOT_SET_UP", vault?.State);
            case nameof(VaultState.SyncRequested) or nameof(VaultState.Syncing):
                return MeetingAnswer.Refused("SYNCING", vault.Value.State);
        }

        var id = Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture);
        var answer = await Advance
            .Fire<VaultMachine>(
                instances,
                VaultMachine.Notes,
                nameof(VaultTrigger.Request),
                Advance.Input(new VaultRequestInput { RequestId = id, RequestedAt = clock.GetUtcNow().ToString("O", CultureInfo.InvariantCulture), Auto = auto }),
                ct
            )
            .ConfigureAwait(false);
        if (answer.Problem is null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(paths.SyncRequest) ?? ".");
            await File.WriteAllTextAsync(paths.SyncRequest, id, ct).ConfigureAwait(false);
        }
        return answer;
    }
}
