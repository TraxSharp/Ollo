namespace Ollo.Context;

/// <summary>
/// What an action item or decision can become (<c>POST …/filing</c>): the ways each set-up source takes it, where it
/// may go, the title it is offered with, and where it was filed already.
/// </summary>
public sealed record FilingOptions
{
    /// <summary><c>action</c> or <c>decision</c>.</summary>
    public required string Kind { get; init; }

    public required string Text { get; init; }

    /// <summary>The title offered for an option that has one; yours to change.</summary>
    public required string Title { get; init; }

    /// <summary>The meeting it came from, and its day (<c>2026-12-03</c>), as the text names them.</summary>
    public required string Meeting { get; init; }

    public required string Date { get; init; }

    /// <summary>Where it went already. A source it went to is not offered again.</summary>
    public required IReadOnlyList<FiledWork> Filed { get; init; }

    public required IReadOnlyList<FilingChoice> Options { get; init; }

    /// <summary>The issues and pull requests named in the meeting (<c>owner/repo#12</c>), latest first: targets for a comment or a decision.</summary>
    public required IReadOnlyList<string> Refs { get; init; }

    /// <summary>The repositories (<c>owner/repo</c>) for a new issue or idea: the meeting's first, then every one the sources know.</summary>
    public required IReadOnlyList<string> Repositories { get; init; }
}
