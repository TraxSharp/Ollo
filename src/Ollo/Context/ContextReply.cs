namespace Ollo.Context;

/// <summary>
/// An answer to a question asked in the meeting about an issue or pull request ("did that fix pass CI?"), read from its
/// sources the moment it was asked: what about it was asked, and what the sources say.
/// </summary>
public sealed record ContextReply
{
    /// <summary>The words the question was asked in.</summary>
    public required string Asked { get; init; }

    /// <summary><c>Checks</c>, <c>Review</c>, <c>State</c> or <c>Assignee</c>.</summary>
    public required string Aspect { get; init; }

    /// <summary>What the sources say about it: <c>GitHub: Checks: 2 failing</c>, each source's after the other.</summary>
    public required string Text { get; init; }

    /// <summary>Seconds from Record where it was asked.</summary>
    public required double At { get; init; }

    /// <summary>The aspects a question may ask about, and the words of a source's note labels that answer each.</summary>
    public static readonly IReadOnlyDictionary<string, string[]> Aspects = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["Checks"] = ["check", "ci", "build", "test", "status", "pipeline"],
        ["Review"] = ["review", "approv"],
        ["Assignee"] = ["assign", "owner"],
        ["State"] = [],
    };

    /// <summary>Whether a note's label has a word that starts with one of <paramref name="words"/> ("CI", "Checks", "Approved"; not "Decided").</summary>
    private static bool Labelled(string label, string[] words) =>
        label.Split((char[])[' ', '-', '_', '/', ':', '(', ')'], StringSplitOptions.RemoveEmptyEntries)
            .Any(part => words.Any(w => part.StartsWith(w, StringComparison.OrdinalIgnoreCase)));

    /// <summary>What a card's sources say about <paramref name="aspect"/>; null when none says anything.</summary>
    public static string? From(ContextCard card, string aspect)
    {
        var parts = new List<string>();
        foreach (var facet in card.Facets.Where(f => f.Problem is null))
            if (string.Equals(aspect, "State", StringComparison.Ordinal))
            {
                if (!string.IsNullOrWhiteSpace(facet.State))
                    parts.Add($"{facet.SourceName}: {facet.State}");
            }
            else if (Aspects.TryGetValue(aspect, out var words))
            {
                var notes = facet.Notes.Where(n => Labelled(n.Label, words)).Take(3).Select(n => $"{n.Label}: {n.Text}").ToList();
                if (notes.Count > 0)
                    parts.Add($"{facet.SourceName}: {string.Join("; ", notes)}");
            }
        return parts.Count == 0 ? null : string.Join(". ", parts);
    }
}
