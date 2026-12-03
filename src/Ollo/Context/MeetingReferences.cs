using System.Globalization;
using System.Text.RegularExpressions;
using Ollo.Summaries;

namespace Ollo.Context;

/// <summary>
/// The issues and pull requests a whole meeting named, for its summary: each turn read by <see cref="ContextSpotter"/>
/// (the repository last named carries from turn to turn, as it does live), and, with or without a context source, any
/// written in full (<c>owner/repo#238</c>, or a GitHub link to one). No model, and nothing leaves the machine: the
/// repositories' names come from the sources, read once per summary (the summarize train's <c>SpotReferences</c>).
/// </summary>
public static partial class MeetingReferences
{
    /// <summary>The most turns kept for one reference: a meeting about one pull request names it all through.</summary>
    public const int MostMentions = 8;

    /// <summary>The most references kept for one meeting.</summary>
    public const int MostReferences = 60;

    /// <summary>Each line around a mention is cut to about this many characters.</summary>
    public const int LineChars = 400;

    /// <summary>
    /// <c>owner/repo#238</c> or <c>github.com/owner/repo/pull/238</c> (<c>issues</c> too), not inside a longer path.
    /// </summary>
    [GeneratedRegex(
        @"(?<![\w./-])(?:https?://)?(?:www\.)?(?:github\.com/)?(?<owner>[A-Za-z0-9](?:[A-Za-z0-9-]{0,38}))/(?<repo>[A-Za-z0-9._-]{1,100})(?:#|/(?:issues|pull|pulls)/)(?<number>\d{1,7})\b",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex Written { get; }

    /// <summary>
    /// The references in <paramref name="turns"/>, in the order first named. With <see cref="RepositoryNames.None"/>
    /// (no source set up) only the ones written in full count.
    /// </summary>
    public static IReadOnlyList<MeetingReference> Find(IReadOnlyList<Turn> turns, RepositoryNames names)
    {
        var order = new List<string>();
        var found = new Dictionary<string, (ContextRef Ref, List<ReferenceMention> Mentions)>(StringComparer.Ordinal);
        KnownRepository? focus = null;
        for (var i = 0; i < turns.Count; i++)
        {
            var turn = turns[i];
            var here = new List<(ContextRef Ref, string Said, int At)>();
            foreach (var (target, at) in WrittenIn(turn.Text))
            {
                here.Add((target, target.ToString(), at));
                focus = new KnownRepository(target.Owner, target.Repo);
            }
            if (names.Count > 0)
            {
                var (spotted, next) = ContextSpotter.Spot(turn.Text, names, focus);
                focus = next;
                foreach (var s in spotted)
                    if (!here.Exists(h => string.Equals(h.Ref.Key, s.Ref.Key, StringComparison.Ordinal)))
                        here.Add((s.Ref, s.Said, Position(turn.Text, s.Ref, s.Said)));
            }
            foreach (var (target, said, at) in here)
            {
                if (!found.TryGetValue(target.Key, out var kept))
                {
                    if (found.Count >= MostReferences)
                        continue;
                    found[target.Key] = kept = (target, []);
                    order.Add(target.Key);
                }
                if (kept.Mentions.Count < MostMentions)
                    kept.Mentions.Add(new ReferenceMention { Turn = turn.Id, At = turn.Start, Said = said, Lines = Around(turns, i, at) });
            }
        }
        return order.Select(k => new MeetingReference { Ref = found[k].Ref.ToString(), Mentions = found[k].Mentions }).ToList();
    }

    /// <summary>The references written in full in <paramref name="text"/>, with where each starts.</summary>
    internal static IEnumerable<(ContextRef Ref, int At)> WrittenIn(string text)
    {
        foreach (Match m in Written.Matches(text))
        {
            if (!int.TryParse(m.Groups["number"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number <= 0)
                continue;
            var repo = m.Groups["repo"].Value.TrimEnd('.');
            if (repo.Length == 0)
                continue;
            yield return (new ContextRef(m.Groups["owner"].Value, repo, number), m.Index);
        }
    }

    /// <summary>Where in the turn the spotter's words are: the number in digits, else the first of its words found.</summary>
    private static int Position(string text, ContextRef target, string said)
    {
        var digits = target.Number.ToString(CultureInfo.InvariantCulture);
        var at = text.IndexOf(digits, StringComparison.Ordinal);
        if (at >= 0)
            return at;
        foreach (var word in said.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length > 2))
        {
            at = text.IndexOf(word, StringComparison.OrdinalIgnoreCase);
            if (at >= 0)
                return at;
        }
        return 0;
    }

    /// <summary>The turn before (its end), the turn (around <paramref name="at"/>) and the turn after (its start).</summary>
    private static List<string> Around(IReadOnlyList<Turn> turns, int i, int at)
    {
        var lines = new List<string>(3);
        if (i > 0)
            lines.Add(Line(turns[i - 1], turns[i - 1].Text.Length));
        lines.Add(Line(turns[i], at));
        if (i + 1 < turns.Count)
            lines.Add(Line(turns[i + 1], 0));
        return lines;
    }

    private static string Line(Turn turn, int at)
    {
        var head = turn.Line[..^turn.Text.Length];
        return head + Clip(turn.Text, LineChars, at);
    }

    /// <summary>The text cut to about <paramref name="most"/> characters with <paramref name="at"/> a third of the way in.</summary>
    internal static string Clip(string text, int most, int at)
    {
        if (text.Length <= most)
            return text;
        var from = Math.Clamp(at - most / 3, 0, text.Length - most);
        return (from > 0 ? "…" : "") + text.Substring(from, most) + (from + most < text.Length ? "…" : "");
    }
}
