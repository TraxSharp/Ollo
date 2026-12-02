using Ollo.Index;

namespace Ollo.Live.Agenda;

/// <summary>
/// How much what is being said now is like an earlier item: by meaning when both have a vector (cosine), else by the
/// share of the item's words said now (a few lines say many more words than an item has, so the item's share, not the
/// overlap of both).
/// </summary>
public static class Likeness
{
    /// <summary>Recall: the least likeness for a card, by meaning and by words.</summary>
    public const double RecallByMeaning = 0.5;

    public const double RecallByWords = 0.5;

    /// <summary>Reversal check: the least likeness for a pair to be asked about.</summary>
    public const double PairByMeaning = 0.5;

    public const double PairByWords = 0.3;

    public static double Of(IReadOnlySet<string> words, float[]? vector, RememberedItem item) =>
        vector is not null && item.Vector is not null ? Vectors.Similarity(vector, item.Vector) : Share(Words.Of(item.Text), words);

    /// <summary>The share of <paramref name="item"/>'s words that are in <paramref name="said"/>, from 0 to 1.</summary>
    public static double Share(IReadOnlySet<string> item, IReadOnlySet<string> said) =>
        item.Count == 0 ? 0 : item.Count(w => said.Contains(w) || said.Any(s => Stem(s, w))) / (double)item.Count;

    /// <summary>The items alike enough, most alike first.</summary>
    public static IEnumerable<RememberedItem> Best(IEnumerable<RememberedItem> items, string said, float[]? vector, double byMeaning, double byWords)
    {
        var words = Words.Of(said);
        return items
            .Select(i => (Item: i, Score: Of(words, vector, i), Bar: vector is not null && i.Vector is not null ? byMeaning : byWords))
            .Where(s => s.Score >= s.Bar)
            .OrderByDescending(s => s.Score)
            .Select(s => s.Item);
    }

    /// <summary>"sent" and "send", "notes" and "note": the same word but for its last letter or two.</summary>
    private static bool Stem(string a, string b) =>
        (a.Length >= 4 && b.Length >= 4 && string.Equals(a[..^1], b[..^1], StringComparison.Ordinal))
        || (a.Length >= 5 && string.Equals(a[..^1], b, StringComparison.Ordinal))
        || (b.Length >= 5 && string.Equals(b[..^1], a, StringComparison.Ordinal));
}
