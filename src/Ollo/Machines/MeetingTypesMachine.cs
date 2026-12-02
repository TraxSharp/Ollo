using System.Text.Json.Nodes;
using Trax.StateMachine;
using Trax.StateMachine.Persistence;
using static Trax.StateMachine.Rules;

namespace Ollo.Machines;

/// <summary>
/// Your own meeting types, owned by the system. One instance; the page sets them in Settings.
/// <code>
/// Active --Set--> Active
/// </code>
/// </summary>
/// <remarks>
/// A meeting or a project names a type by its key. A type you delete is no longer found, so its meetings are
/// summarized as General from then on; summaries already made keep their sections.
/// </remarks>
public sealed class MeetingTypesMachine : Machine<MeetingTypesState, MeetingTypesTrigger>
{
    public const string MachineId = "meeting-types";
    public const int MostTypes = 30;
    public const int MostSections = 8;
    public const int LongestKey = 40;
    public const int LongestName = 40;
    public const int LongestInstruction = 300;

    public static readonly MachineKey Key = MachineKey.Of("types");

    private static readonly Reduction KeepTypes = Set((MeetingTypesContext c) => c.Types).FromInput((SetMeetingTypesInput i) => i.Types);

    public static JsonObject ContextFor() => new() { ["types"] = new JsonArray() };

    protected override void Configure(IMachineBuilder<MeetingTypesState, MeetingTypesTrigger> m)
    {
        m.Id(MachineId).Version(1).SystemOwned().StartsAt(MeetingTypesState.Active, ContextFor);

        m.In(MeetingTypesState.Active)
            .Context<MeetingTypesContext>()
            .On(MeetingTypesTrigger.Set)
            .WithInput<SetMeetingTypesInput>()
            .Reduce(KeepTypes)
            .To(MeetingTypesState.Active);
    }
}
