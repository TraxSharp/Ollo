using System.Text.Json.Nodes;
using Trax.StateMachine;
using Trax.StateMachine.Persistence;
using static Trax.StateMachine.Rules;

namespace Ollo.Machines;

/// <summary>
/// Your corrections for words speech recognition gets wrong, owned by the system. One instance; the page sets them.
/// <code>
/// Active --Set--> Active
/// </code>
/// </summary>
/// <remarks>
/// The transcripts and summaries on disk are never rewritten: the rules are applied whenever they're read (the page,
/// search, questions, the Obsidian notes, and the transcript a summary is made from), so a new rule fixes past
/// meetings too, and removing one undoes it.
/// </remarks>
public sealed class CorrectionsMachine : Machine<CorrectionsState, CorrectionsTrigger>
{
    public const string MachineId = "corrections";
    public const int MostRules = 200;
    public const int LongestPhrase = 100;
    public const int MostDismissed = 300;

    public static readonly MachineKey Key = MachineKey.Of("rules");

    private static readonly Reduction KeepRules = SetAll(
        Set((CorrectionsContext c) => c.Rules).FromInput((SetCorrectionsInput i) => i.Rules),
        Set((CorrectionsContext c) => c.Dismissed).FromInput((SetCorrectionsInput i) => i.Dismissed)
    );

    public static JsonObject ContextFor() => new() { ["rules"] = new JsonArray() };

    protected override void Configure(IMachineBuilder<CorrectionsState, CorrectionsTrigger> m)
    {
        m.Id(MachineId).Version(1).SystemOwned().StartsAt(CorrectionsState.Active, ContextFor);

        m.In(CorrectionsState.Active)
            .Context<CorrectionsContext>()
            .On(CorrectionsTrigger.Set)
            .WithInput<SetCorrectionsInput>()
            .Reduce(KeepRules)
            .To(CorrectionsState.Active);
    }
}
