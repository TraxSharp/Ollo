using System.Text.Json.Nodes;
using Trax.StateMachine;
using Trax.StateMachine.Persistence;

namespace Ollo.Machines;

/// <summary>
/// The one link to the model server, owned by the system, moved by the health train every 30 s and by summaries.
/// <code>
/// Unknown --Seen--> Available --Claim--> Busy --Release (or 45 min)--> Available
///    └--Missing--> Unavailable <--Missing-- Available, Busy;  Unavailable --Seen--> Available
/// </code>
/// </summary>
/// <remarks>
/// A meeting is moved to Summarizing only while the link is Available (Trax has no guard that reads another machine,
/// so the health train and <c>summarizeMeeting</c> check it first), so a summary waits for the model instead of failing.
/// </remarks>
public sealed class ModelLinkMachine : Machine<ModelLinkState, ModelLinkTrigger>
{
    public const string MachineId = "model-link";

    public static readonly MachineKey Key = MachineKey.Of("lmstudio");

    public static readonly TimeSpan LongestClaim = TimeSpan.FromMinutes(45);

    public static JsonObject ContextFor(string model) => new() { ["model"] = model };

    protected override void Configure(IMachineBuilder<ModelLinkState, ModelLinkTrigger> m)
    {
        m.Id(MachineId).Version(1).SystemOwned().StartsAt(ModelLinkState.Unknown, () => ContextFor("unknown"));

        m.In(ModelLinkState.Unknown)
            .Context<ModelLinkContext>()
            .On(ModelLinkTrigger.Seen)
            .To(ModelLinkState.Available)
            .On(ModelLinkTrigger.Missing)
            .To(ModelLinkState.Unavailable);

        m.In(ModelLinkState.Available)
            .Context<ModelLinkContext>()
            .On(ModelLinkTrigger.Claim)
            .To(ModelLinkState.Busy)
            .On(ModelLinkTrigger.Missing)
            .To(ModelLinkState.Unavailable);

        m.In(ModelLinkState.Busy)
            .Context<ModelLinkContext>()
            .After(LongestClaim)
            .GoTo(ModelLinkState.Available)
            .On(ModelLinkTrigger.Release)
            .To(ModelLinkState.Available)
            .On(ModelLinkTrigger.Missing)
            .To(ModelLinkState.Unavailable);

        m.In(ModelLinkState.Unavailable)
            .Context<ModelLinkContext>()
            .On(ModelLinkTrigger.Seen)
            .To(ModelLinkState.Available);
    }
}
