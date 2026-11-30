using Ollo.Summaries;
using Ollo.Trains.Checks.Claims;
using Trax.Core.Functional;
using Trax.Effect.Services.EffectJunction;
using Trax.Mediator.Services.TrainBus;

namespace Ollo.Trains.Summarize.Junctions;

/// <summary>
/// Checks each decision and action item against the turns it cites (<see cref="CheckClaimTrain"/>, one run each). One
/// that cites no turns is a "maybe" without asking.
/// </summary>
public class CheckNotes(ITrainBus bus, ILogger<CheckNotes> log) : EffectJunction<Review, Unit>
{
    private const string What = "the decisions and action items against the transcript";

    public override async Task<Unit> Run(Review input)
    {
        var notes = input.Notes;
        var decisions = new List<Evidence>(notes.Decisions.Count);
        for (var i = 0; i < notes.Decisions.Count; i++)
            decisions.Add(await Check(input, "decision", notes.Decisions[i], notes.EvidenceOfDecision(i)).ConfigureAwait(false));
        var actions = new List<ActionItem>(notes.ActionItems.Count);
        foreach (var a in notes.ActionItems)
            actions.Add(a with { Evidence = await Check(input, "action item", $"{a.Owner}: {a.Task}", a.Evidence).ConfigureAwait(false) });
        input.Notes = notes with { DecisionEvidence = decisions, ActionItems = actions };
        return Unit.Default;
    }

    private async Task<Evidence> Check(Review review, string kind, string item, Evidence? evidence)
    {
        evidence ??= new Evidence();
        if (evidence.Turns.Count == 0)
            return evidence with { Maybe = true };
        if (review.Skipped.Contains(What))
            return evidence;
        var claim = new Claim { Kind = kind, Item = item, Excerpt = review.Excerpt(evidence.Turns) };
        var verdict = await Checking.Try(review, What, log, () => bus.RunAsync<ClaimVerdict>(claim, CancellationToken)).ConfigureAwait(false);
        return verdict is null ? evidence : evidence with { Support = verdict.Probability, Maybe = verdict.Maybe };
    }
}
