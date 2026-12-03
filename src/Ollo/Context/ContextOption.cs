namespace Ollo.Context;

/// <summary>An answer a question offers.</summary>
public sealed record ContextOption(string Label, string? Description, bool Recommended);
