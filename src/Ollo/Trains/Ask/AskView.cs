namespace Ollo.Trains.Ask;

public sealed record AskView
{
    /// <summary>Markdown; null when there is a problem.</summary>
    public string? Answer { get; init; }

    public required IReadOnlyList<AskSourceView> Sources { get; init; }

    /// <summary>
    /// Null when answered. <c>BAD_QUESTION</c>, <c>NO_MEETINGS</c> (nothing transcribed yet), <c>MODEL_UNAVAILABLE</c>,
    /// <c>LOCAL_ONLY_UNAVAILABLE</c> (a Keep-local project, and no local model connected), or <c>MODEL_FAILED</c>.
    /// </summary>
    public string? Problem { get; init; }

    /// <summary>How many meetings of Keep-local projects were left out, because the question went to the cloud model.</summary>
    public int LeftOut { get; init; }

    /// <summary><c>cloud</c> or <c>local</c>: which model answered.</summary>
    public string? Where { get; init; }

    /// <summary>The cloud provider that answered, when <see cref="Where"/> is cloud.</summary>
    public string? Provider { get; init; }

    public static AskView Refused(string problem) => new() { Sources = [], Problem = problem };
}
