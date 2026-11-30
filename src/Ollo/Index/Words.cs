using System.Text.RegularExpressions;

namespace Ollo.Index;

/// <summary>Matching by words, for when there is no embedding model: the content words two texts share.</summary>
public static partial class Words
{
    private static readonly HashSet<string> Common = new(StringComparer.OrdinalIgnoreCase)
    {
        "the", "and", "for", "are", "was", "were", "will", "with", "that", "this", "have", "has", "from", "into", "they",
        "them", "their", "then", "than", "there", "what", "when", "who", "how", "should", "would", "could", "can", "about",
        "you", "your", "our", "its", "not", "but", "all", "any", "out", "get", "got", "also", "just", "like", "yeah",
    };

    public static IReadOnlySet<string> Of(string text) =>
        NotAWord.Split(text).Where(w => w.Length >= 3 && !Common.Contains(w)).Select(w => w.ToLowerInvariant()).ToHashSet(StringComparer.Ordinal);

    /// <summary>Shared words over all words (Jaccard), from 0 to 1.</summary>
    public static double Overlap(IReadOnlySet<string> a, IReadOnlySet<string> b) =>
        a.Count == 0 || b.Count == 0 ? 0 : a.Intersect(b, StringComparer.Ordinal).Count() / (double)a.Union(b, StringComparer.Ordinal).Count();

    [GeneratedRegex(@"[^\p{L}\p{N}]+", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex NotAWord { get; }
}
