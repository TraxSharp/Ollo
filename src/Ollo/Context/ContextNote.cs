namespace Ollo.Context;

/// <summary>One detail of a facet: <c>Checks: failing</c>, <c>Decided: …</c>.</summary>
public sealed record ContextNote(string Label, string Text, string? Url = null);
