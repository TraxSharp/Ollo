namespace Ollo.Context;

/// <summary>One of several things a question asks at once: its words, a short heading, and the answers it offers.</summary>
public sealed record ContextQuestionPart(string Text, string? Header, bool MultiSelect, IReadOnlyList<ContextOption> Options);
