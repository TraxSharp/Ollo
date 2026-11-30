using Ollo.Catalog;
using Ollo.Summaries;
using Ollo.Trains.Checks.Misheard;
using Trax.Core.Functional;
using Trax.Effect.Services.EffectJunction;
using Trax.Mediator.Services.TrainBus;

namespace Ollo.Trains.Summarize.Junctions;

/// <summary>
/// Turns the words the summarizer thinks were misheard into correction suggestions: each must be in the turn it names,
/// not be one you dismissed or already have a rule for, and pass <see cref="CheckMisheardTrain"/>.
/// </summary>
public class CheckSuggestions(ITrainBus bus, MeetingCatalog catalog, ILogger<CheckSuggestions> log) : EffectJunction<Review, Unit>
{
    private const int Most = 8;

    public override async Task<Unit> Run(Review input)
    {
        var corrections = await catalog.Corrections(CancellationToken).ConfigureAwait(false);
        var rules = new Corrector(corrections.Rules);
        var dismissed = new HashSet<string>(corrections.Dismissed ?? [], StringComparer.OrdinalIgnoreCase);
        foreach (var m in (input.Notes.Misheard ?? []).DistinctBy(m => m.Heard.Trim(), StringComparer.OrdinalIgnoreCase).Take(Most))
        {
            var heard = m.Heard.Trim();
            var meant = m.Meant.Trim();
            if (heard.Length == 0 || meant.Length == 0 || string.Equals(heard, meant, StringComparison.OrdinalIgnoreCase) || dismissed.Contains(heard))
                continue;
            if (m.Turn < 1 || m.Turn > input.Turns.Count || !input.Turns[m.Turn - 1].Text.Contains(heard, StringComparison.OrdinalIgnoreCase))
                continue;
            if (!string.Equals(rules.Fix(heard), heard, StringComparison.Ordinal))
                continue;
            var turn = input.Turns[m.Turn - 1];
            var words = new HeardWords { Line = turn.Line, Heard = heard, Suggested = meant };
            var verdict = await Checking
                .Try(input, "the suggested corrections", log, () => bus.RunAsync<MisheardVerdict>(words, CancellationToken))
                .ConfigureAwait(false);
            if (verdict is { Keep: true })
                input.Suggestions.Add(new CorrectionSuggestion { Heard = heard, Meant = meant, Line = turn.Line, At = turn.Start, Probability = verdict.Probability });
        }
        return Unit.Default;
    }
}
