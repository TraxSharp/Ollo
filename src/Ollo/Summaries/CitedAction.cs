namespace Ollo.Summaries;

/// <summary>An action item as the model writes it: owner, task and the turns it comes from.</summary>
public sealed record CitedAction
{
    public string Owner { get; init; } = "Unassigned";

    public string Task { get; init; } = "";

    public IReadOnlyList<int> Turns { get; init; } = [];
}
