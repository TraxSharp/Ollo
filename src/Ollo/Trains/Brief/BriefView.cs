namespace Ollo.Trains.Brief;

public sealed record BriefView
{
    /// <summary>Action items from the project's recent meetings that nobody has ticked, newest meeting first.</summary>
    public required IReadOnlyList<BriefItem> OpenItems { get; init; }

    /// <summary>The decisions of the project's last three meetings.</summary>
    public required IReadOnlyList<BriefItem> Decisions { get; init; }
}
