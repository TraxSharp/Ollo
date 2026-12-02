using System.Text.RegularExpressions;
using Ollo.Machines;
using Ollo.Trains.Transcribe;

namespace Ollo.Summaries;

/// <summary>
/// Applies the correction rules to text. A rule matches its words whole, ignoring case, with any spaces, dots or
/// hyphens between them: "K 8 S" also matches "K.8.S." and "k8s".
/// </summary>
public sealed class Corrector
{
    public static readonly Corrector None = new([]);

    private readonly List<(Regex Pattern, string To)> _rules;

    public Corrector(IReadOnlyList<CorrectionRule> rules)
    {
        Rules = rules;
        _rules = [];
        foreach (var r in rules)
            if (Pattern(r.From) is { } pattern)
                _rules.Add((pattern, r.To));
    }

    public IReadOnlyList<CorrectionRule> Rules { get; }

    public string Fix(string text)
    {
        if (_rules.Count == 0 || text.Length == 0)
            return text;
        foreach (var (pattern, to) in _rules)
            text = pattern.Replace(text, to.Replace("$", "$$", StringComparison.Ordinal));
        return text;
    }

    public IReadOnlyList<TranscriptLine> Fix(IReadOnlyList<TranscriptLine> lines) =>
        _rules.Count == 0 ? lines : lines.Select(l => l with { Text = Fix(l.Text) }).ToList();

    public MeetingSummary? Fix(MeetingSummary? summary) =>
        summary is null || _rules.Count == 0
            ? summary
            : summary with
            {
                Notes = summary.Notes with
                {
                    Gist = Fix(summary.Notes.Gist),
                    Summary = Fix(summary.Notes.Summary),
                    Decisions = summary.Notes.Decisions.Select(Fix).ToList(),
                    ActionItems = summary.Notes.ActionItems.Select(a => a with { Owner = Fix(a.Owner), Task = Fix(a.Task) }).ToList(),
                    Questions = summary.Notes.Questions.Select(Fix).ToList(),
                    Sections = summary.Notes.Sections?.Select(n => n with { Items = n.Items.Select(Fix).ToList() }).ToList(),
                },
            };

    /// <summary>The rule's words, escaped, joined by optional spaces, dots or hyphens, and bounded by non-letters.</summary>
    public static Regex? Pattern(string from)
    {
        var words = Split(from);
        if (words.Length == 0)
            return null;
        var body = string.Join(@"[\s.\-]*", words.Select(Regex.Escape));
        return new Regex(
            $@"(?<![\p{{L}}\p{{N}}]){body}(?![\p{{L}}\p{{N}}])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
            TimeSpan.FromMilliseconds(250)
        );
    }

    private static string[] Split(string from) =>
        from.Split([' ', '\t', '.', '-'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
