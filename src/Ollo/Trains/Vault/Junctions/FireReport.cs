using System.Globalization;
using Ollo.Audio;
using Ollo.Machines;
using Ollo.Trains.Commands;
using Trax.Effect.Services.EffectJunction;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Vault.Junctions;

/// <summary>
/// Records what the Mac reported: the remote (without any credentials in its URL), and the meetings with changes not
/// pushed yet. Problems: <c>BAD_REMOTE</c> (over 300 characters, or with control characters).
/// </summary>
public class FireReport(IMachineInstances instances, TimeProvider clock) : EffectJunction<ReportVaultInput, MeetingAnswer>
{
    public override async Task<MeetingAnswer> Run(ReportVaultInput input)
    {
        await instances.Start<VaultMachine>(VaultMachine.Notes, VaultMachine.ContextFor("notes"), CancellationToken).ConfigureAwait(false);
        var remote = string.IsNullOrWhiteSpace(input.Remote) ? null : Remotes.WithoutCredentials(input.Remote.Trim());
        if (remote is { Length: > 300 } || (remote?.Any(char.IsControl) ?? false))
            return MeetingAnswer.Refused("BAD_REMOTE");
        var changed = (input.Changed ?? []).Where(MeetingPaths.IsSha256).Distinct(StringComparer.Ordinal).Take(VaultBounds.Changed).ToArray();
        return await Advance
            .Fire<VaultMachine>(
                instances,
                VaultMachine.Notes,
                remote is null ? nameof(VaultTrigger.Unconfigured) : nameof(VaultTrigger.Report),
                Advance.Input(
                    new VaultReportInput
                    {
                        Remote = remote,
                        CheckedAt = clock.GetUtcNow().ToString("O", CultureInfo.InvariantCulture),
                        Changed = changed,
                        ChangedFiles = Math.Max(0, input.ChangedFiles ?? 0),
                    }
                ),
                CancellationToken
            )
            .ConfigureAwait(false);
    }
}
