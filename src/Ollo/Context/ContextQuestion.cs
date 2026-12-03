namespace Ollo.Context;

/// <summary>
/// A question waiting on a person, with the answers it offers (one may be recommended). Most ask one thing
/// (<see cref="Text"/>, <see cref="Options"/>); a question may ask several at once (<see cref="Parts"/>), each
/// answered in turn; one with no options takes words.
/// </summary>
public sealed record ContextQuestion
{
    /// <summary>What the source needs to take the answer back (<see cref="IAnswersQuestions.Answer"/>); opaque to the rest.</summary>
    public required string Id { get; init; }

    /// <summary>What asked it: the source's name for it (<c>design review</c>).</summary>
    public string? Asker { get; init; }

    public required string Text { get; init; }

    /// <summary>The answers offered, for a question that asks one thing; empty: it takes words (or see <see cref="Parts"/>).</summary>
    public required IReadOnlyList<ContextOption> Options { get; init; }

    /// <summary>For a question that asks several things at once: each of them, answered together, in this order.</summary>
    public IReadOnlyList<ContextQuestionPart> Parts { get; init; } = [];

    /// <summary>How many answers it takes: one per part, or one.</summary>
    public int Answers => Math.Max(1, Parts.Count);
}
