namespace Ollo.Context;

/// <summary>One thing waiting on you in a source: a review asked of you, your pull request with failing checks, an issue assigned to you…</summary>
public sealed record BriefItem
{
    /// <summary>The source's key (<see cref="IContextSource.Key"/>).</summary>
    public required string Source { get; init; }

    public required string SourceName { get; init; }

    /// <summary>One of <see cref="BriefKinds"/>.</summary>
    public required string Kind { get; init; }

    /// <summary>The issue or pull request it is about, or null when it's on none (a draft not filed yet).</summary>
    public ContextRef? Ref { get; init; }

    public required string Title { get; init; }

    /// <summary>Why it's yours, short: "sam asked for your review", "checks failing".</summary>
    public required string Why { get; init; }

    public string? Url { get; init; }

    /// <summary>When it began to wait, or last moved.</summary>
    public DateTimeOffset? At { get; init; }
}
