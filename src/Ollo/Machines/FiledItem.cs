using System.ComponentModel.DataAnnotations;

namespace Ollo.Machines;

/// <summary>
/// One of a summary's action items or decisions you filed out of the meeting (an issue, a comment, an idea, a decision
/// on an issue), matched by its kind and text: where it went, so it isn't filed there twice and the page links to it.
/// </summary>
public sealed record FiledItem
{
    /// <summary>"action" or "decision".</summary>
    [MaxLength(10)]
    public string Kind { get; init; } = "";

    [MaxLength(EntryLimits.Mark)]
    public string Text { get; init; } = "";

    /// <summary>The context source it went to: "github", "server:tracker.example.org".</summary>
    [MaxLength(40)]
    public string Source { get; init; } = "";

    /// <summary>The source's name, as the page shows it.</summary>
    [MaxLength(60)]
    public string SourceName { get; init; } = "";

    /// <summary>How it went: "issue", "comment", "idea", "decision".</summary>
    [MaxLength(20)]
    public string How { get; init; } = "";

    /// <summary>Where: "owner/repo#12" or "owner/repo".</summary>
    [MaxLength(200)]
    public string Target { get; init; } = "";

    [MaxLength(2000)]
    public string Url { get; init; } = "";

    [MaxLength(300)]
    public string Title { get; init; } = "";

    /// <summary>When, as an ISO 8601 instant.</summary>
    [MaxLength(40)]
    public string At { get; init; } = "";
}
