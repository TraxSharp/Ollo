namespace Ollo.Context;

/// <summary>An answer to a question or one of its parts: the options chosen by their labels, and/or words of your own.</summary>
public sealed record ContextAnswer(IReadOnlyList<string> Selected, string? Other)
{
    public static ContextAnswer Words(string text) => new([], text);

    public static ContextAnswer Option(string label) => new([label], Other: null);
}
