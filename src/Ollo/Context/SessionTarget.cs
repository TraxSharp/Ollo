namespace Ollo.Context;

/// <summary>Something in a session a meeting may settle: a review's open thread, a spec's section, or a question.</summary>
public sealed record SessionTarget
{
    /// <summary><c>thread</c>, <c>section</c> or <c>question</c>.</summary>
    public required string Type { get; init; }

    /// <summary>Opaque: sent back unchanged.</summary>
    public required string Id { get; init; }

    public required string Title { get; init; }

    public string Text { get; init; } = "";

    /// <summary><c>open</c> ones are the ones a meeting may settle.</summary>
    public string State { get; init; } = "open";

    /// <summary>A question's options (none: answered in words).</summary>
    public IReadOnlyList<ContextOption> Options { get; init; } = [];

    public static readonly IReadOnlySet<string> Types = new HashSet<string>(StringComparer.Ordinal) { "thread", "section", "question" };
}
