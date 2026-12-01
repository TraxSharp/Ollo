using System.Globalization;
using System.Text.Json.Nodes;
using Ollo.Audio;
using Ollo.Catalog;
using Ollo.Machines;
using Ollo.Trains.Commands;
using Trax.Effect.Services.EffectJunction;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Vault.Junctions;

public class FireProgress(IMachineInstances instances, MeetingCatalog catalog, TimeProvider clock) : EffectJunction<SyncProgressInput, MeetingAnswer>
{
    public override async Task<MeetingAnswer> Run(SyncProgressInput input)
    {
        var vault = await catalog.Vault(CancellationToken).ConfigureAwait(false);
        if (vault is null)
            return MeetingAnswer.Refused("NO_VAULT");
        if (!string.Equals(vault.Value.Context.RequestId, input.RequestId, StringComparison.Ordinal))
            return MeetingAnswer.Refused("STALE", vault.Value.State);
        var now = clock.GetUtcNow().ToString("O", CultureInfo.InvariantCulture);
        (string trigger, JsonNode? data) = input.Step switch
        {
            "started" => (nameof(VaultTrigger.Started), null),
            "finished" => (
                nameof(VaultTrigger.Finished),
                Advance.Input(
                    new VaultFinishedInput
                    {
                        SyncedAt = now,
                        Head = input.Head is { Length: <= 64 } head ? head : null,
                        Pulled = Math.Max(0, input.Pulled ?? 0),
                        Pushed = Math.Max(0, input.Pushed ?? 0),
                        Conflicts = [.. (input.Conflicts ?? []).Take(VaultBounds.Conflicts).Select(c => c.Length > VaultBounds.Conflict ? c[..VaultBounds.Conflict] : c)],
                        Changed = [.. (input.Changed ?? []).Where(MeetingPaths.IsSha256).Distinct(StringComparer.Ordinal).Take(VaultBounds.Changed)],
                        ChangedFiles = Math.Max(0, input.ChangedFiles ?? 0),
                    }
                )
            ),
            "failed" => (
                nameof(VaultTrigger.Fail),
                Advance.Input(new VaultFailedInput { Error = Tail(input.Error ?? "git failed"), FailedAt = now })
            ),
            _ => ("", null),
        };
        if (trigger.Length == 0)
            return MeetingAnswer.Refused("BAD_STEP", vault.Value.State);
        return await Advance.Fire<VaultMachine>(instances, VaultMachine.Notes, trigger, data, CancellationToken).ConfigureAwait(false);
    }

    private static string Tail(string text) => text.Length <= VaultBounds.Error ? text : text[^VaultBounds.Error..];
}
