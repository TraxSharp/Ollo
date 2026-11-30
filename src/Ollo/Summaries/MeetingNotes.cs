namespace Ollo.Summaries;

/// <summary>What the model writes for a meeting, or for one part of a long one.</summary>
public sealed record MeetingNotes
{
    public string Gist { get; init; } = "";

    /// <summary>Markdown.</summary>
    public string Summary { get; init; } = "";

    public IReadOnlyList<string> Decisions { get; init; } = [];

    public IReadOnlyList<ActionItem> ActionItems { get; init; } = [];

    public IReadOnlyList<string> Questions { get; init; } = [];

    /// <summary>
    /// 3–5 topic tags the model suggests (lowercase, hyphenated). Null on summaries made before auto-tagging, which the
    /// health train summarizes again once.
    /// </summary>
    public IReadOnlyList<string>? Tags { get; init; }
}
