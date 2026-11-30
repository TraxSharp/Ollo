using System.Text.Json.Nodes;
using Trax.StateMachine;
using Trax.StateMachine.Persistence;

namespace Ollo.Machines;

/// <summary>
/// One live-transcription session per page recording, owned by the system.
/// <code>
/// (startLive) Live --End (endLive)--> Ended
///              └────after 6 h───────────┘
/// </code>
/// </summary>
/// <remarks>
/// The page's audio is taken only for a session the app holds open (<c>startLive</c> opens it, <c>endLive</c> or six
/// hours closes it). The lines are a preview kept in memory: the meeting's own transcript, made from the uploaded
/// recording, is the record.
/// </remarks>
public sealed class LiveMachine : Machine<LiveState, LiveTrigger>
{
    public const string MachineId = "live";

    public static readonly TimeSpan LongestSession = TimeSpan.FromHours(6);

    public static MachineKey KeyFor(string id) => MachineKey.Of(id);

    public static JsonObject ContextFor(string id) => new() { ["id"] = id };

    protected override void Configure(IMachineBuilder<LiveState, LiveTrigger> m)
    {
        m.Id(MachineId).Version(1).SystemOwned().StartsAt(LiveState.Live, () => ContextFor(new string('0', 32)));

        m.In(LiveState.Live)
            .Context<LiveContext>()
            .After(LongestSession)
            .GoTo(LiveState.Ended)
            .On(LiveTrigger.End)
            .To(LiveState.Ended);

        m.In(LiveState.Ended).Context<LiveContext>();
    }
}
