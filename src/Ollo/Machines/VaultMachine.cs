using System.Text.Json.Nodes;
using Trax.StateMachine;
using Trax.StateMachine.Persistence;
using static Trax.StateMachine.Rules;

namespace Ollo.Machines;

/// <summary>
/// The notes vault's sync with its git remote, owned by the system. Git runs on the Mac (the sync job, with the access
/// you gave git for that remote: an https token or an SSH key); this machine is the one record of where a sync stands,
/// which the page shows.
/// <code>
/// NotSetUp --Report (has a remote)--> Idle --Request (page)--> SyncRequested --Started (Mac)--> Syncing --Finished--> Idle
///    ▲ └───────Unconfigured────────────┘                           │ after 5 min                   └─Fail / 15 min─> Failed
///    └────────────────── Unconfigured ───── Idle, Failed           └──────────────> Failed --Request--> SyncRequested
/// </code>
/// </summary>
public sealed class VaultMachine : Machine<VaultState, VaultTrigger>
{
    public const string MachineId = "vault";

    /// <summary>The one vault so far: <c>~/Ollo/notes</c>. More vaults would be more keys.</summary>
    public static readonly MachineKey Notes = MachineKey.Of("notes");

    public static readonly TimeSpan Unanswered = TimeSpan.FromMinutes(5);

    public static readonly TimeSpan LongestSync = TimeSpan.FromMinutes(15);

    private static readonly Reduction KeepReport = SetAll(
        Set((VaultContext c) => c.Remote).FromInput((VaultReportInput i) => i.Remote),
        Set((VaultContext c) => c.CheckedAt).FromInput((VaultReportInput i) => i.CheckedAt),
        Set((VaultContext c) => c.Changed).FromInput((VaultReportInput i) => i.Changed),
        Set((VaultContext c) => c.ChangedFiles).FromInput((VaultReportInput i) => i.ChangedFiles)
    );

    private static readonly Reduction KeepRequest = SetAll(
        Set((VaultContext c) => c.RequestId).FromInput((VaultRequestInput i) => i.RequestId),
        Set((VaultContext c) => c.RequestedAt).FromInput((VaultRequestInput i) => i.RequestedAt),
        Set((VaultContext c) => c.LastAuto).FromInput((VaultRequestInput i) => i.Auto)
    );

    private static readonly Reduction KeepAutoSync = Set((VaultContext c) => c.AutoSync).FromInput((VaultAutoSyncInput i) => i.Enabled);

    private static readonly Reduction KeepFinished = SetAll(
        Set((VaultContext c) => c.SyncedAt).FromInput((VaultFinishedInput i) => i.SyncedAt),
        Set((VaultContext c) => c.CheckedAt).FromInput((VaultFinishedInput i) => i.SyncedAt),
        Set((VaultContext c) => c.Head).FromInput((VaultFinishedInput i) => i.Head),
        Set((VaultContext c) => c.Pulled).FromInput((VaultFinishedInput i) => i.Pulled),
        Set((VaultContext c) => c.Pushed).FromInput((VaultFinishedInput i) => i.Pushed),
        Set((VaultContext c) => c.Conflicts).FromInput((VaultFinishedInput i) => i.Conflicts),
        Set((VaultContext c) => c.Changed).FromInput((VaultFinishedInput i) => i.Changed),
        Set((VaultContext c) => c.ChangedFiles).FromInput((VaultFinishedInput i) => i.ChangedFiles)
    );

    private static readonly Reduction KeepFailure = SetAll(
        Set((VaultContext c) => c.Error).FromInput((VaultFailedInput i) => i.Error),
        Set((VaultContext c) => c.FailedAt).FromInput((VaultFailedInput i) => i.FailedAt)
    );

    public static JsonObject ContextFor(string name) => new() { ["name"] = name };

    protected override void Configure(IMachineBuilder<VaultState, VaultTrigger> m)
    {
        m.Id(MachineId).Version(1).SystemOwned().StartsAt(VaultState.NotSetUp, () => ContextFor("notes"));
        WaitingStates(m);
        SyncingStates(m);
    }

    private static void WaitingStates(IMachineBuilder<VaultState, VaultTrigger> m)
    {
        m.In(VaultState.NotSetUp)
            .Context<VaultContext>()
            .On(VaultTrigger.Report).WithInput<VaultReportInput>().Reduce(KeepReport).To(VaultState.Idle)
            .On(VaultTrigger.Unconfigured).WithInput<VaultReportInput>().Reduce(KeepReport).To(VaultState.NotSetUp)
            .On(VaultTrigger.SetAutoSync).WithInput<VaultAutoSyncInput>().Reduce(KeepAutoSync).To(VaultState.NotSetUp);

        m.In(VaultState.Idle)
            .Context<VaultContext>()
            .On(VaultTrigger.Report).WithInput<VaultReportInput>().Reduce(KeepReport).To(VaultState.Idle)
            .On(VaultTrigger.Unconfigured).WithInput<VaultReportInput>().Reduce(KeepReport).To(VaultState.NotSetUp)
            .On(VaultTrigger.Request).WithInput<VaultRequestInput>().Reduce(KeepRequest).To(VaultState.SyncRequested)
            .On(VaultTrigger.SetAutoSync).WithInput<VaultAutoSyncInput>().Reduce(KeepAutoSync).To(VaultState.Idle);

        m.In(VaultState.Failed)
            .Context<VaultContext>()
            .On(VaultTrigger.Report).WithInput<VaultReportInput>().Reduce(KeepReport).To(VaultState.Failed)
            .On(VaultTrigger.Unconfigured).WithInput<VaultReportInput>().Reduce(KeepReport).To(VaultState.NotSetUp)
            .On(VaultTrigger.Request).WithInput<VaultRequestInput>().Reduce(KeepRequest).To(VaultState.SyncRequested)
            .On(VaultTrigger.SetAutoSync).WithInput<VaultAutoSyncInput>().Reduce(KeepAutoSync).To(VaultState.Failed);
    }

    private static void SyncingStates(IMachineBuilder<VaultState, VaultTrigger> m)
    {
        m.In(VaultState.SyncRequested)
            .Context<VaultContext>()
            .After(Unanswered).GoTo(VaultState.Failed)
            .On(VaultTrigger.Started).To(VaultState.Syncing)
            .On(VaultTrigger.SetAutoSync).WithInput<VaultAutoSyncInput>().Reduce(KeepAutoSync).To(VaultState.SyncRequested);

        m.In(VaultState.Syncing)
            .Context<VaultContext>()
            .After(LongestSync).GoTo(VaultState.Failed)
            .On(VaultTrigger.Finished).WithInput<VaultFinishedInput>().Reduce(KeepFinished).To(VaultState.Idle)
            .On(VaultTrigger.Fail).WithInput<VaultFailedInput>().Reduce(KeepFailure).To(VaultState.Failed)
            .On(VaultTrigger.SetAutoSync).WithInput<VaultAutoSyncInput>().Reduce(KeepAutoSync).To(VaultState.Syncing);
    }
}
