namespace Ollo.Context;

/// <summary>One source's view of a reference: what it knows that the others don't.</summary>
public sealed record ContextFacet
{
    /// <summary>The source's key (<see cref="IContextSource.Key"/>): <c>github</c>, <c>server:tracker.example.org</c>.</summary>
    public required string Source { get; init; }

    /// <summary>What the page calls the source: GitHub, Tracker.</summary>
    public required string SourceName { get; init; }

    /// <summary><c>issue</c> or <c>pullRequest</c>; null when the source doesn't say.</summary>
    public string? Kind { get; init; }

    public string? Title { get; init; }

    /// <summary>As the source puts it: <c>OPEN</c>, <c>CLOSED</c>, <c>MERGED</c>, or the source's own word (<c>Review</c>).</summary>
    public string? State { get; init; }

    public string? Url { get; init; }

    /// <summary>The source's details, in its order: label and text, and a link where there is one.</summary>
    public IReadOnlyList<ContextNote> Notes { get; init; } = [];

    /// <summary>A question the source waits on a person to answer (a design review's), which the meeting may settle.</summary>
    public ContextQuestion? Question { get; init; }

    /// <summary>Why the source has nothing: <c>NOT_FOUND</c>, <c>SIGN_IN</c> (its sign-in was refused or ran out), <c>FAILED</c>.</summary>
    public string? Problem { get; init; }

    public static ContextFacet Missing(IContextSource source, string problem) =>
        new() { Source = source.Key, SourceName = source.Name, Problem = problem };
}
