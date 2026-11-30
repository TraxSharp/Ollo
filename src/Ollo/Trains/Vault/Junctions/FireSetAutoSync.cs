using Ollo.Audio;
using Ollo.Machines;
using Ollo.Trains.Commands;
using Trax.Effect.Services.EffectJunction;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Vault.Junctions;

/// <summary>Records the switch on the vault, and leaves it where the sync job reads it without its key.</summary>
public class FireSetAutoSync(IMachineInstances instances, MeetingPaths paths) : EffectJunction<SetAutoSyncInput, MeetingAnswer>
{
    public override async Task<MeetingAnswer> Run(SetAutoSyncInput input)
    {
        await instances.Start<VaultMachine>(VaultMachine.Notes, VaultMachine.ContextFor("notes"), CancellationToken).ConfigureAwait(false);
        var answer = await Advance
            .Fire<VaultMachine>(
                instances,
                VaultMachine.Notes,
                nameof(VaultTrigger.SetAutoSync),
                Advance.Input(new VaultAutoSyncInput { Enabled = input.Enabled }),
                CancellationToken
            )
            .ConfigureAwait(false);
        if (answer.Problem is null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(paths.AutoSyncSetting) ?? ".");
            await File.WriteAllTextAsync(paths.AutoSyncSetting, input.Enabled ? "on" : "off", CancellationToken).ConfigureAwait(false);
        }
        return answer;
    }
}
