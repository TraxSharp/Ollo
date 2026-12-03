using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Ollo.Decisions;
using Ollo.Live.Agenda;
using Trax.Core.Decisions;

namespace Ollo.Tests.Eval;

/// <summary>
/// Puts the scenes' checks to the model the way a live tick does, in one of four modes:
/// <list type="bullet">
/// <item><c>tick</c>: each scene is a tick, its first round in one batch, then its second (what LiveChecks does);</item>
/// <item><c>full</c>: the busiest tick, every batch filled up to <see cref="LivePlan.FirstRound"/> questions (and the
/// second round to <see cref="LivePlan.SecondRound"/>), across scenes;</item>
/// <item><c>small</c>: batches of at most <see cref="Small"/> questions;</item>
/// <item><c>single</c>: each check in a request of its own.</item>
/// </list>
/// Batches go through <see cref="DecisionBatch"/> with the decider <c>LiveChecks</c> hands it, so the requests are Ollo's own.
/// </summary>
public sealed class EvalRunner(EvalHost host, string model)
{
    public const int Small = 4;

    private int _batches;

    public static IReadOnlyList<string> Modes { get; } = ["tick", "full", "small", "single"];

    public async Task<IReadOnlyList<EvalRecord>> Run(string mode, IReadOnlyList<EvalScene> scenes, CancellationToken ct)
    {
        var records = new List<EvalRecord>();
        foreach (var (round, batch) in Batches(mode, scenes))
            records.AddRange(await Batch(mode, round, batch, ct).ConfigureAwait(false));
        return records;
    }

    private static IEnumerable<(int Round, IReadOnlyList<EvalCheck> Checks)> Batches(string mode, IReadOnlyList<EvalScene> scenes) =>
        mode switch
        {
            "tick" => scenes.SelectMany(s => new[] { (1, s.First), (2, s.Second) }).Where(b => b.Item2.Count > 0),
            "full" => Packed(scenes.SelectMany(s => s.First), LivePlan.FirstRound, 1).Concat(Packed(scenes.SelectMany(s => s.Second), LivePlan.SecondRound, 2)),
            "small" => Packed(scenes.SelectMany(s => s.First), Small, 1).Concat(Packed(scenes.SelectMany(s => s.Second), Small, 2)),
            "single" => scenes.SelectMany(s => s.First.Select(c => (1, (IReadOnlyList<EvalCheck>)[c])).Concat(s.Second.Select(c => (2, (IReadOnlyList<EvalCheck>)[c])))),
            _ => throw new ArgumentException($"No mode {mode}: one of {string.Join(", ", Modes)}.", nameof(mode)),
        };

    /// <summary>The checks in order, in batches of up to <paramref name="most"/> questions.</summary>
    private static IEnumerable<(int, IReadOnlyList<EvalCheck>)> Packed(IEnumerable<EvalCheck> checks, int most, int round)
    {
        var batch = new List<EvalCheck>();
        foreach (var check in checks)
        {
            if (batch.Count > 0 && batch.Sum(c => c.Questions) + check.Questions > most)
            {
                yield return (round, batch);
                batch = [];
            }
            batch.Add(check);
        }
        if (batch.Count > 0)
            yield return (round, batch);
    }

    /// <summary>Runs the checks together, as LiveChecks' Batch does, and reads what each was answered and what its train made of it.</summary>
    public async Task<IReadOnlyList<EvalRecord>> Batch(string mode, int round, IReadOnlyList<EvalCheck> checks, CancellationToken ct)
    {
        foreach (var c in checks)
            host.Answers.TryRemove(c.Id, out _);
        var routed = new ConcurrentDictionary<string, (IReadOnlyDictionary<string, string>? Routed, string? Error)>(StringComparer.Ordinal);
        var runs = checks.Select<EvalCheck, Func<Task>>(c => async () =>
        {
            EvalTap.Check.Value = c.Id;
            try
            {
                routed[c.Id] = (await c.Run(host.Services, ct).ConfigureAwait(false), null);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                routed[c.Id] = (null, $"{e.GetType().Name}: {e.Message}");
            }
        }).ToList();
        var started = TimeProvider.System.GetTimestamp();
        var scope = host.Services.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
            await DecisionBatch.Run(Deciders.Model(scope.ServiceProvider), Deciders.MergesStates(scope.ServiceProvider), runs, LiveChecks.Gather, TimeProvider.System).ConfigureAwait(false);
        var ms = TimeProvider.System.GetElapsedTime(started).TotalMilliseconds;
        var batch = ++_batches;
        var questions = checks.Sum(c => c.Questions);
        return [.. checks.SelectMany(c => c.Labels.Select(l => Record(mode, round, batch, questions, ms, c, l, routed.GetValueOrDefault(c.Id))))];
    }

    private EvalRecord Record(string mode, int round, int batch, int questions, double ms, EvalCheck c, EvalLabel l, (IReadOnlyDictionary<string, string>? Routed, string? Error) outcome)
    {
        var seen = host.Answers.GetValueOrDefault(c.Id);
        var answers = (seen as DecisionResult)?.Answers;
        var answer = answers?.GetValueOrDefault(l.Key) ?? (c.Questions == 1 && answers?.Count == 1 ? answers.Values.Single() : null);
        var (choice, confidence, p) = answer switch
        {
            YesNoAnswer y => ((string?)(y.Probability >= 0.5 ? "Yes" : "No"), (double?)Math.Max(y.Probability, 1 - y.Probability), (double?)y.Probability),
            ChoiceAnswer x => ((string?)x.Choice, (double?)x.Confidence, (double?)null),
            _ => ((string?)null, (double?)null, (double?)null),
        };
        return new EvalRecord
        {
            Model = model, Mode = mode, Scene = c.Scene, Check = c.Id, Kind = l.Kind, Gold = l.Gold, Choice = choice, Confidence = confidence, Probability = p,
            Routed = outcome.Routed?.GetValueOrDefault(l.Key),
            Error = outcome.Error ?? (seen as Exception)?.Message ?? (answer is null ? "no answer for this question" : null),
            Round = round, Batch = batch, BatchQuestions = questions, BatchMs = ms,
        };
    }
}
