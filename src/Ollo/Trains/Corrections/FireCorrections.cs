using Ollo.Machines;
using Ollo.Trains.Commands;
using Trax.Effect.Services.EffectJunction;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Corrections;

/// <summary>
/// Tidies the rules (trimmed; one without words dropped; a phrase given twice keeps its last), starts the corrections
/// machine if it has never been set, and fires Set. Problems: <c>BAD_RULE</c>, <c>TOO_MANY_RULES</c>.
/// </summary>
public class FireCorrections(IMachineInstances instances, Catalog.MeetingCatalog catalog) : EffectJunction<SaveCorrectionsCommand, MeetingAnswer>
{
    public override async Task<MeetingAnswer> Run(SaveCorrectionsCommand input)
    {
        var rules = input.Rules
            .Select(r => new CorrectionRule { From = r.From.Trim(), To = r.To.Trim() })
            .Where(r => Summaries.Corrector.Pattern(r.From) is not null)
            .Reverse()
            .DistinctBy(r => r.From, StringComparer.OrdinalIgnoreCase)
            .Reverse()
            .ToArray();
        if (rules.Length > CorrectionsMachine.MostRules)
            return MeetingAnswer.Refused("TOO_MANY_RULES");
        if (rules.Any(r => Bad(r.From) || Bad(r.To)))
            return MeetingAnswer.Refused("BAD_RULE");
        var dismissed = (input.Dismissed ?? (await catalog.Corrections(CancellationToken).ConfigureAwait(false)).Dismissed ?? [])
            .Select(d => d.Trim())
            .Where(d => d.Length > 0 && !Bad(d))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .TakeLast(CorrectionsMachine.MostDismissed)
            .ToArray();

        await instances.Start<CorrectionsMachine>(CorrectionsMachine.Key, CorrectionsMachine.ContextFor(), CancellationToken).ConfigureAwait(false);
        return await Advance
            .Fire<CorrectionsMachine>(
                instances,
                CorrectionsMachine.Key,
                nameof(CorrectionsTrigger.Set),
                Advance.Input(new SetCorrectionsInput { Rules = rules, Dismissed = dismissed }),
                CancellationToken
            )
            .ConfigureAwait(false);
    }

    private static bool Bad(string s) => s.Length > CorrectionsMachine.LongestPhrase || s.Any(char.IsControl);
}
