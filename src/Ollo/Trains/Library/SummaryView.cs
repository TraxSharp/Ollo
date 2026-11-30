namespace Ollo.Trains.Library;

public sealed record SummaryView
{
    /// <summary>False until the meeting has been summarized.</summary>
    public required bool Ready { get; init; }

    public string? Gist { get; init; }

    /// <summary>Markdown.</summary>
    public string? Summary { get; init; }

    public required IReadOnlyList<string> Decisions { get; init; }

    public required IReadOnlyList<ActionItemView> ActionItems { get; init; }

    public required IReadOnlyList<string> Questions { get; init; }

    public string? Model { get; init; }

    public DateTimeOffset? MadeAt { get; init; }
}
