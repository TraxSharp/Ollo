namespace Ollo.Summaries;

/// <summary>What the model writes for a meeting, or for one part of a long one.</summary>
public sealed record MeetingNotes
{
    /// <summary>The title the summarizer suggests filing the meeting under. Null on older summaries.</summary>
    public string? Title { get; init; }

    public string Gist { get; init; } = "";

    /// <summary>Markdown.</summary>
    public string Summary { get; init; } = "";

    public IReadOnlyList<string> Decisions { get; init; } = [];

    /// <summary>Where each decision comes from, in the same order as <see cref="Decisions"/>. Null on older summaries.</summary>
    public IReadOnlyList<Evidence>? DecisionEvidence { get; init; }

    public IReadOnlyList<ActionItem> ActionItems { get; init; } = [];

    public IReadOnlyList<string> Questions { get; init; } = [];

    /// <summary>
    /// 3–5 topic tags the model suggests (lowercase, hyphenated). Null on summaries made before auto-tagging, which the
    /// health train summarizes again once.
    /// </summary>
    public IReadOnlyList<string>? Tags { get; init; }

    /// <summary>Words the summarizer thinks were misheard, before they are checked (see <see cref="MeetingSummary.Suggestions"/>).</summary>
    public IReadOnlyList<MisheardWords>? Misheard { get; init; }

    /// <summary>The evidence for the decision at <paramref name="i"/>, or null.</summary>
    public Evidence? EvidenceOfDecision(int i) => DecisionEvidence is { } e && i < e.Count ? e[i] : null;
}
