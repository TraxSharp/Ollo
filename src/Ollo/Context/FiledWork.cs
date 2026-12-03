namespace Ollo.Context;

/// <summary>What a source made of filed work: where it is now, and what it is called there.</summary>
public sealed record FiledWork
{
    public required string Url { get; init; }

    public required string Title { get; init; }

    /// <summary>The source's key: <c>github</c>, <c>server:tracker.example.org</c>.</summary>
    public required string Source { get; init; }

    public required string SourceName { get; init; }

    /// <summary>The option it went as (<see cref="FilingOption.How"/>).</summary>
    public required string How { get; init; }

    /// <summary><c>owner/repo#12</c> or <c>owner/repo</c>.</summary>
    public required string Target { get; init; }

    /// <summary>When it was filed (set by the routes, from their clock).</summary>
    public DateTimeOffset At { get; init; }
}
