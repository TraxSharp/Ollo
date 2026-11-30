using System.Globalization;
using Ollo.Index;
using Ollo.Summaries;
using Ollo.Trains.Checks.Reversal;
using Trax.Core.Functional;
using Trax.Effect.Services.EffectJunction;
using Trax.Mediator.Services.TrainBus;

namespace Ollo.Trains.Summarize.Junctions;

/// <summary>
/// Pairs each decision made here with the project's earlier decisions most like it (by meaning with an embedding model,
/// else by shared words), and asks <see cref="CompareDecisionsTrain"/> whether it reverses them.
/// </summary>
public class FindReversals(ITrainBus bus, EarlierMeetings earlier, MeetingIndexer indexer, ILogger<FindReversals> log)
    : EffectJunction<Review, Unit>
{
    private const string What = "earlier decisions";
    private const int Meetings = 10;
    private const int Pairs = 8;

    private sealed record Past(EarlierMeeting From, string Decision);

    public override async Task<Unit> Run(Review input)
    {
        var today = input.Notes.Decisions.Where((_, i) => input.Notes.EvidenceOfDecision(i)?.Maybe != true).ToList();
        var past = (await earlier.Of(input, Meetings, CancellationToken).ConfigureAwait(false))
            .SelectMany(m => m.Notes.Decisions.Where((_, i) => m.Notes.EvidenceOfDecision(i)?.Maybe != true).Select(d => new Past(m, d)))
            .Take(60)
            .ToList();
        if (today.Count == 0 || past.Count == 0)
            return Unit.Default;
        foreach (var (now, then) in (await Pair(input, today, past).ConfigureAwait(false)).Take(Pairs))
        {
            var pair = new DecisionPair { Earlier = then.Decision, EarlierOn = then.From.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Today = now };
            var verdict = await Checking.Try(input, What, log, () => bus.RunAsync<ReversalVerdict>(pair, CancellationToken)).ConfigureAwait(false);
            if (verdict is { Reverses: true })
                input.Reversals.Add(new Reversal
                {
                    Decision = now, EarlierSha256 = then.From.Sha256, EarlierTitle = then.From.Title, EarlierDate = then.From.Date,
                    Earlier = then.Decision, Probability = verdict.Probability,
                });
        }
        return Unit.Default;
    }

    /// <summary>For each decision today, the two earlier ones most like it, most alike pairs first.</summary>
    private async Task<List<(string Now, Past Then)>> Pair(Review review, List<string> today, List<Past> past)
    {
        var vectors = review.Index is null
            ? null
            : await Checking
                .Try(review, What, log, () => indexer.Queries([.. today.Select(Queries.ForDecision), .. past.Select(p => p.Decision)], CancellationToken))
                .ConfigureAwait(false);
        var scored = new List<(string, Past, double)>();
        for (var i = 0; i < today.Count; i++)
        {
            var words = Words.Of(today[i]);
            var row = past.Select((p, j) => (p, Score: vectors is null ? Words.Overlap(words, Words.Of(p.Decision)) : Vectors.Similarity(vectors[i], vectors[today.Count + j])));
            scored.AddRange(row.Where(r => r.Score >= (vectors is null ? 0.2 : 0.5)).OrderByDescending(r => r.Score).Take(2).Select(r => (today[i], r.p, r.Score)));
        }
        return scored.OrderByDescending(s => s.Item3).Select(s => (s.Item1, s.Item2)).ToList();
    }
}
