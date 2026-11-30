namespace Ollo.Trains.Ask;

/// <summary>The model's answer: Markdown, and the numbers of the meetings it used.</summary>
public sealed record ModelAnswer
{
    public string Answer { get; init; } = "";

    public IReadOnlyList<int> Sources { get; init; } = [];
}
