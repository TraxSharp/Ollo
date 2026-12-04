using Ollo.Index;
using Ollo.Live.Agenda;

namespace Ollo.Context;

/// <summary>
/// Recognises an issue or pull request from what people mean rather than its number: "the zip code bug", "Kim's
/// sign-up PR". What was said is matched against the titles of the ones Ollo already knows (what waits on you, read at
/// Record) by their words, on this Mac, with no model and nothing sent; a match is only a suggestion, which the person
/// confirms before its card is looked up.
/// </summary>
public static class ContextByMeaning
{
    /// <summary>The least share of a title's words said, for a match on the words alone.</summary>
    public const double ByWords = 0.6;

    /// <summary>With the person it's about named and a kind word ("PR", "bug"), this share of the title is enough.</summary>
    public const double WithName = 0.3;

    /// <summary>A title's words too common in titles to tell one from another.</summary>
    private static readonly HashSet<string> Generic = new(StringComparer.Ordinal)
    {
        "fix", "fixes", "fixed", "add", "adds", "added", "update", "updates", "remove", "use", "make", "new", "issue", "bug", "feat", "chore",
        "pull", "request", "support", "when", "after", "before", "some", "more", "page",
    };

    /// <summary>The words a source says why something is yours with ("sam asked for your review"): the rest are names.</summary>
    private static readonly HashSet<string> WhyWords = new(StringComparer.Ordinal)
    {
        "asked", "asks", "for", "your", "you", "review", "reviews", "requested", "request", "changes", "assigned", "mentioned", "checks", "check",
        "failing", "failed", "waiting", "waits", "approved", "approve", "comment", "commented", "answer", "question", "design", "session", "open",
        "draft", "merge", "conflicts", "has", "have", "the", "and", "pull", "issue",
    };

    private static readonly HashSet<string> KindWords = new(StringComparer.Ordinal) { "pr", "prs", "pull", "issue", "issues", "bug", "ticket", "change", "branch" };

    /// <summary>The known items the lines seem to mean, best first; each at most once.</summary>
    public static IReadOnlyList<BriefItem> Match(string said, IReadOnlyList<BriefItem> known)
    {
        var words = Words.Of(said);
        var all = Tokens(said);
        var kind = all.Overlaps(KindWords);
        return known
            .Where(i => i.Ref is not null)
            .Select(i => (Item: i, Score: Score(i, words, all, kind)))
            .Where(s => s.Score > 0)
            .OrderByDescending(s => s.Score)
            .DistinctBy(s => s.Item.Ref?.Key, StringComparer.Ordinal)
            .Select(s => s.Item)
            .ToList();
    }

    private static double Score(BriefItem item, IReadOnlySet<string> words, IReadOnlySet<string> all, bool kind)
    {
        var title = Words.Of(item.Title).Where(w => !Generic.Contains(w)).ToHashSet(StringComparer.Ordinal);
        if (title.Count == 0)
            return 0;
        var share = Likeness.Share(title, words);
        var matched = (int)Math.Round(share * title.Count, MidpointRounding.AwayFromZero);
        if (matched >= 2 && share >= ByWords)
            return share;
        // "Kim's sign-up PR": the person it's about (as the source says why it's yours), a kind word, and part of the title.
        // A source's aside in brackets ("assigned to you (In Progress)") names a state, not a person.
        var named = Tokens(item.Why.Split('(')[0]).Any(w => w.Length >= 3 && !WhyWords.Contains(w) && Words.Of(w).Count > 0 && all.Contains(w));
        return named && kind && matched >= 1 && share >= WithName ? share : 0;
    }

    private static HashSet<string> Tokens(string text) =>
        text.Split((char[])[' ', '\'', '’', ',', '.', '?', '!', ':', ';', '-', '"', '(', ')'], StringSplitOptions.RemoveEmptyEntries)
            .Select(t => t.ToLowerInvariant())
            .ToHashSet(StringComparer.Ordinal);
}
