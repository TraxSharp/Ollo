namespace Ollo.Trains.Ask;

public sealed record AskView
{
    /// <summary>Markdown; null when there is a problem.</summary>
    public string? Answer { get; init; }

    public required IReadOnlyList<AskSourceView> Sources { get; init; }

    /// <summary>
    /// Null when answered. <c>BAD_QUESTION</c>, <c>NO_MEETINGS</c> (nothing transcribed yet), <c>MODEL_UNAVAILABLE</c>,
    /// or <c>MODEL_FAILED</c>.
    /// </summary>
    public string? Problem { get; init; }

    public static AskView Refused(string problem) => new() { Sources = [], Problem = problem };
}
