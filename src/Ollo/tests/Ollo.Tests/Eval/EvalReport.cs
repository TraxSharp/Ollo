using System.Globalization;
using System.Text;

namespace Ollo.Tests.Eval;

/// <summary>
/// The evaluation's tables, as Markdown, from every run's records: per model and mode, per model and kind, calibration
/// and latency. "At the bar" is what Ollo would do with the answer, past the train's bar: show it right, miss it, show it
/// wrongly (a wrong option shown counts as wrong), or rightly stay quiet.
/// </summary>
public static class EvalReport
{
    /// <summary>The answers Ollo shows nothing for: below a yes/no's bar, a question still open, an item not mentioned, an owner unclear.</summary>
    public static IReadOnlySet<string> Quiet { get; } = new HashSet<string>(StringComparer.Ordinal) { "No", "StillOpen", "NotMentioned", "Unclear" };

    public static IReadOnlyList<string> Kinds { get; } =
    [
        "TagLive.Decision", "TagLive.Action", "TagLive.Question", "SpotRecall", "FollowQuestion", "FollowUpItem", "MatchSection", "FindOwner", "CompareDecisions",
    ];

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string Markdown(IReadOnlyList<EvalRecord> records, string title)
    {
        var md = new StringBuilder();
        var models = records.Select(r => r.Model).Distinct(StringComparer.Ordinal).ToList();
        md.Append(Inv, $"# {title}\n\n");
        md.Append(Inv, $"{records.Where(r => r.Gold is not null).Select(r => (r.Check, r.Kind)).Distinct().Count()} labelled questions, {records.Select(r => r.Scene).Distinct(StringComparer.Ordinal).Count()} scenes. ");
        md.Append("Accuracy: the model's own answer (a yes/no at 0.5) against the gold. At the bar: what Ollo does with it past the train's bar. ");
        md.Append("ECE: expected calibration error of the confidence in the answer given, over 10 bins.\n\n");
        Overall(md, records, models);
        PerKind(md, records, models);
        AcrossModes(md, records, models);
        Reliability(md, records, models);
        Latency(md, records, models);
        Strong(md, records, models);
        Failures(md, records);
        return md.ToString();
    }

    private static void Overall(StringBuilder md, IReadOnlyList<EvalRecord> records, List<string> models)
    {
        md.Append("## Per model and mode\n\n| Model | Mode | Scored | Accuracy | At the bar | Shown right | Missed | Shown wrongly | Malformed | ECE |\n|---|---|---|---|---|---|---|---|---|---|\n");
        foreach (var model in models)
            foreach (var mode in EvalRunner.Modes)
                if (Scored(records, model, mode, kind: null) is { Count: > 0 } s)
                    md.Append(Inv, $"| {model} | {mode} | {s.Count} | {Pct(Accuracy(s))} | {Pct(AtTheBar(s))} | {Count(s, "right")} | {Count(s, "missed")} | {Count(s, "wrong")} | {Malformed(s)} | {Ece(s):0.00} |\n");
        md.Append('\n');
    }

    private static void PerKind(StringBuilder md, IReadOnlyList<EvalRecord> records, List<string> models)
    {
        md.Append("## Per model and kind (tick: each scene one live tick, as LiveChecks asks)\n\n| Model | Kind | n | Accuracy | At the bar | Shown right | Missed | Shown wrongly | Malformed | ECE |\n|---|---|---|---|---|---|---|---|---|---|\n");
        foreach (var model in models)
            foreach (var kind in Kinds)
                if (Scored(records, model, "tick", kind) is { Count: > 0 } s)
                    md.Append(Inv, $"| {model} | {kind} | {s.Count} | {Pct(Accuracy(s))} | {Pct(AtTheBar(s))} | {Count(s, "right")} | {Count(s, "missed")} | {Count(s, "wrong")} | {Malformed(s)} | {Ece(s):0.00} |\n");
        md.Append('\n');
    }

    private static void AcrossModes(StringBuilder md, IReadOnlyList<EvalRecord> records, List<string> models)
    {
        md.Append("## Batch size: accuracy (at the bar) per kind and mode\n\nfull: batches filled to 16 questions (8 in the second round); tick: one scene a batch; small: up to 4 questions; single: one check a request.\n\n");
        md.Append("| Model | Kind | ").AppendJoin(" | ", EvalRunner.Modes).Append(" |\n|---|---|").Append(string.Concat(EvalRunner.Modes.Select(_ => "---|"))).Append('\n');
        foreach (var model in models)
            foreach (var kind in Kinds.Append(element: null))
            {
                var cells = EvalRunner.Modes.Select(mode => Scored(records, model, mode, kind) is { Count: > 0 } s ? $"{Pct(Accuracy(s))} ({Pct(AtTheBar(s))})" : "");
                md.Append(Inv, $"| {model} | {kind ?? "**all**"} | {string.Join(" | ", cells)} |\n");
            }
        md.Append('\n');
    }

    private static void Reliability(StringBuilder md, IReadOnlyList<EvalRecord> records, List<string> models)
    {
        double[] edges = [0, 0.5, 0.7, 0.8, 0.9, 0.95, 1.0001];
        md.Append("## Reliability (tick, every kind): confidence in the answer given against how often it was right\n\n| Model | Confidence | n | Mean confidence | Right |\n|---|---|---|---|---|\n");
        foreach (var model in models)
        {
            var s = Scored(records, model, "tick", kind: null).Where(r => r.Confidence is not null).ToList();
            for (var i = 0; i < edges.Length - 1; i++)
            {
                var bin = s.Where(r => r.Confidence >= edges[i] && r.Confidence < edges[i + 1]).ToList();
                if (bin.Count > 0)
                    md.Append(Inv, $"| {model} | {edges[i]:0.00}–{Math.Min(1, edges[i + 1]):0.00} | {bin.Count} | {bin.Average(r => r.Confidence ?? 0):0.00} | {Pct(Accuracy(bin))} |\n");
            }
        }
        md.Append('\n');
    }

    private static void Latency(StringBuilder md, IReadOnlyList<EvalRecord> records, List<string> models)
    {
        md.Append("## Latency\n\nA request is a batch (all its questions in one generation with the chat models). Per question: the batch's time over its questions.\n\n");
        md.Append("| Model | Mode | Round | Requests | Questions per request | Median ms | p90 ms | Max ms | ms per question |\n|---|---|---|---|---|---|---|---|---|\n");
        foreach (var model in models)
            foreach (var mode in EvalRunner.Modes)
                foreach (var round in new[] { 1, 2 })
                {
                    var batches = records.Where(r => Same(r.Model, model) && Same(r.Mode, mode) && r.Round == round)
                        .GroupBy(r => r.Batch).Select(g => (Ms: g.First().BatchMs, Questions: g.First().BatchQuestions)).ToList();
                    if (batches.Count == 0)
                        continue;
                    var ms = batches.Select(b => b.Ms).Order().ToList();
                    md.Append(Inv, $"| {model} | {mode} | {round} | {batches.Count} | {batches.Average(b => b.Questions):0.0} | {Quantile(ms, 0.5):0} | {Quantile(ms, 0.9):0} | {ms[^1]:0} | {ms.Sum() / batches.Sum(b => b.Questions):0} |\n");
                }
        md.Append('\n');
    }

    private static void Strong(StringBuilder md, IReadOnlyList<EvalRecord> records, List<string> models)
    {
        md.Append("## TagLive at its two bars (tick): offered and put on the agenda at 0.5, noted on the recording at 0.85\n\n| Model | Kind | Yes in gold | Shown at 0.5: right / wrong | Noted at 0.85: right / wrong |\n|---|---|---|---|---|\n");
        foreach (var model in models)
            foreach (var kind in Kinds.Where(k => k.StartsWith("TagLive", StringComparison.Ordinal)))
            {
                var s = Scored(records, model, "tick", kind).Where(r => r.Probability is not null).ToList();
                string At(double bar) => $"{s.Count(r => r.Probability >= bar && Same(r.Gold, "Yes"))} / {s.Count(r => r.Probability >= bar && Same(r.Gold, "No"))}";
                if (s.Count > 0)
                    md.Append(Inv, $"| {model} | {kind} | {s.Count(r => Same(r.Gold, "Yes"))} of {s.Count} | {At(0.5)} | {At(0.85)} |\n");
            }
        md.Append('\n');
    }

    private static void Failures(StringBuilder md, IReadOnlyList<EvalRecord> records)
    {
        var failed = records.Where(r => r.Error is not null).GroupBy(r => (r.Model, r.Mode, r.Error)).OrderByDescending(g => g.Count()).Take(20).ToList();
        md.Append("## Malformed or failed answers\n\n");
        if (failed.Count == 0)
            md.Append("None.\n");
        foreach (var g in failed)
            md.Append(Inv, $"- {g.Key.Model}, {g.Key.Mode}: {g.Count()} questions: {g.Key.Error}\n");
    }

    public static IReadOnlyList<EvalRecord> Scored(IReadOnlyList<EvalRecord> records, string model, string mode, string? kind) =>
        [.. records.Where(r => r.Gold is not null && Same(r.Model, model) && Same(r.Mode, mode) && (kind is null || Same(r.Kind, kind)))];

    public static double Accuracy(IReadOnlyList<EvalRecord> s) => s.Count == 0 ? 0 : s.Count(r => Same(r.Choice, r.Gold)) / (double)s.Count;

    public static double AtTheBar(IReadOnlyList<EvalRecord> s) => s.Count == 0 ? 0 : s.Count(r => Outcome(r) is "right" or "quiet") / (double)s.Count;

    /// <summary>right (shown, and the gold), wrong (shown, not the gold), missed (the gold shows, nothing shown), quiet (rightly nothing).</summary>
    public static string Outcome(EvalRecord r)
    {
        var shown = r.Routed is not null && !Quiet.Contains(r.Routed);
        var should = r.Gold is not null && !Quiet.Contains(r.Gold);
        return (shown, should) switch
        {
            (true, true) when Same(r.Routed, r.Gold) => "right",
            (true, _) => "wrong",
            (false, true) => "missed",
            _ => "quiet",
        };
    }

    /// <summary>Expected calibration error: over 10 equal bins of confidence, the gap between confidence and accuracy, weighted by size.</summary>
    public static double Ece(IReadOnlyList<EvalRecord> s)
    {
        var answered = s.Where(r => r.Confidence is not null).ToList();
        if (answered.Count == 0)
            return 0;
        return answered.GroupBy(r => Math.Min(9, (int)((r.Confidence ?? 0) * 10)))
            .Sum(bin => bin.Count() / (double)answered.Count * Math.Abs(bin.Average(r => r.Confidence ?? 0) - Accuracy([.. bin])));
    }

    private static int Count(IReadOnlyList<EvalRecord> s, string outcome) => s.Count(r => Same(Outcome(r), outcome));

    private static int Malformed(IReadOnlyList<EvalRecord> s) => s.Count(r => r.Choice is null);

    private static double Quantile(List<double> sorted, double q) => sorted[Math.Min(sorted.Count - 1, (int)Math.Ceiling(q * sorted.Count) - 1)];

    private static string Pct(double v) => string.Create(Inv, $"{v * 100:0}%");

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.Ordinal);
}
