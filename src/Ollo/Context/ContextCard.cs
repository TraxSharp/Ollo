namespace Ollo.Context;

/// <summary>
/// What a meeting is shown for one reference: every configured source's <see cref="ContextFacet"/> of it, side by side.
/// The title, kind, state and link are the first source's that has them.
/// </summary>
public sealed record ContextCard
{
    /// <summary><c>owner/repo#number</c>.</summary>
    public required string Ref { get; init; }

    public required string Repository { get; init; }

    public required int Number { get; init; }

    /// <summary><c>issue</c>, <c>pullRequest</c>, or null when no source found it.</summary>
    public string? Kind { get; init; }

    public string? Title { get; init; }

    public string? State { get; init; }

    public string? Url { get; init; }

    /// <summary>One per source that answered, in the order the sources are set up (GitHub, then the context servers).</summary>
    public required IReadOnlyList<ContextFacet> Facets { get; init; }

    /// <summary>Whether any source found it.</summary>
    public bool Found => Kind is not null;

    public static ContextCard Of(ContextRef target, IReadOnlyList<ContextFacet> facets)
    {
        var known = facets.Where(f => f.Problem is null).ToList();
        return new ContextCard
        {
            Ref = target.ToString(), Repository = target.Repository, Number = target.Number, Facets = facets,
            Kind = known.Select(f => f.Kind).FirstOrDefault(k => k is not null),
            Title = known.Select(f => f.Title).FirstOrDefault(t => !string.IsNullOrWhiteSpace(t)),
            State = known.Select(f => f.State).FirstOrDefault(s => s is not null),
            Url = known.Select(f => f.Url).FirstOrDefault(u => u is not null),
        };
    }
}
