namespace Ollo.Context;

/// <summary>
/// What waits on you in every source that gives briefs (<see cref="IGivesBriefs"/>), together: <c>GET /context/brief</c>,
/// and the live agenda's "Waiting on you".
/// </summary>
public sealed record ContextBrief
{
    public static readonly ContextBrief None = new() { Sources = [], Items = [], Problems = [] };

    /// <summary>The keys of the sources asked: none when no source that gives briefs is set up.</summary>
    public required IReadOnlyList<string> Sources { get; init; }

    /// <summary>Grouped by kind (<see cref="BriefKinds.Order"/>), each kind newest first; one per kind and reference.</summary>
    public required IReadOnlyList<BriefItem> Items { get; init; }

    /// <summary>The sources that failed this time.</summary>
    public required IReadOnlyList<BriefProblem> Problems { get; init; }

    /// <summary>
    /// The sources' items as one list: in <see cref="BriefKinds.Order"/>, newest first within a kind, and the same kind of
    /// thing about the same reference once (the first source's: GitHub before the context servers).
    /// </summary>
    public static IReadOnlyList<BriefItem> Merge(IEnumerable<IReadOnlyList<BriefItem>> bySource)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var items = new List<BriefItem>();
        foreach (var item in bySource.SelectMany(s => s))
            if (item.Ref is null || seen.Add(item.Kind + " " + item.Ref.Key))
                items.Add(item);
        return items
            .OrderBy(i => Rank(i.Kind))
            .ThenByDescending(i => i.At ?? DateTimeOffset.MinValue)
            .ToList();
    }

    private static int Rank(string kind)
    {
        for (var i = 0; i < BriefKinds.Order.Count; i++)
            if (string.Equals(BriefKinds.Order[i], kind, StringComparison.Ordinal))
                return i;
        return BriefKinds.Order.Count;
    }
}
