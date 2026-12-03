namespace Ollo.Context;

/// <summary>One way to file an item, as the page's picker offers it: a source's option, and the text it would send.</summary>
public sealed record FilingChoice
{
    /// <summary>The source's key: <c>github</c>, <c>server:tracker.example.org</c>.</summary>
    public required string Source { get; init; }

    public required string SourceName { get; init; }

    /// <summary>The option (<see cref="FilingOption.How"/>), sent back to file it.</summary>
    public required string How { get; init; }

    /// <summary>"New issue", "Comment": the picker adds the target ("in owner/repo", "on owner/repo#12").</summary>
    public required string Name { get; init; }

    /// <summary>It goes on an issue or pull request; otherwise in a repository.</summary>
    public required bool OnRef { get; init; }

    /// <summary>It is sent with a title, which you may change.</summary>
    public required bool Titled { get; init; }

    /// <summary>The text sent, the title aside, exactly as the source will get it.</summary>
    public required string Body { get; init; }
}
