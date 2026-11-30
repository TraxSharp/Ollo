namespace Ollo.Trains.Library;

public sealed record SearchView
{
    public required IReadOnlyList<SearchHitView> Hits { get; init; }

    /// <summary>True when there were more than the 200 hits returned.</summary>
    public required bool More { get; init; }
}
