namespace Ollo.Context;

/// <summary>What the person sends to a session they joined: a decision, an answer, an open question or a comment, on one of its targets or the whole.</summary>
public sealed record SessionContribution
{
    public required string Participant { get; init; }

    /// <summary><c>decision</c>, <c>answer</c>, <c>question</c> or <c>comment</c>.</summary>
    public required string Kind { get; init; }

    public string? TargetType { get; init; }

    public string? TargetId { get; init; }

    public required string Text { get; init; }

    /// <summary>For an answer to a question with options: the labels chosen.</summary>
    public IReadOnlyList<string>? Options { get; init; }

    public const int LongestText = 4000;

    public static readonly IReadOnlySet<string> Kinds = new HashSet<string>(StringComparer.Ordinal) { "decision", "answer", "question", "comment" };
}
