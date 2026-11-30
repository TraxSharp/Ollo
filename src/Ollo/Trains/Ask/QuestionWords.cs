using System.Text.RegularExpressions;

namespace Ollo.Trains.Ask;

/// <summary>The words of a question worth searching for: three letters or more, without the common ones.</summary>
internal static partial class QuestionWords
{
    private static readonly HashSet<string> Common = new(StringComparer.OrdinalIgnoreCase)
    {
        "the", "and", "for", "are", "was", "were", "what", "when", "who", "whom", "why", "how", "did", "does", "do",
        "about", "with", "that", "this", "these", "those", "have", "has", "had", "our", "your", "you", "they", "them",
        "from", "into", "any", "all", "which", "where", "there", "their", "will", "would", "should", "could", "can",
        "say", "said", "tell", "meeting", "meetings", "discuss", "discussed", "decide", "decided", "last", "ever",
    };

    public static IReadOnlyList<string> Of(string question) =>
        NotAWord
            .Split(question)
            .Select(w => w.Trim('-', '\''))
            .Where(w => w.Length >= 3 && !Common.Contains(w))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    [GeneratedRegex(@"[^\p{L}\p{N}'-]+", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex NotAWord { get; }
}
