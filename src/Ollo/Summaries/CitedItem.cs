namespace Ollo.Summaries;

/// <summary>A decision as the model writes it: the text and the turns it comes from.</summary>
public sealed record CitedItem
{
    public string Text { get; init; } = "";

    public IReadOnlyList<int> Turns { get; init; } = [];
}
