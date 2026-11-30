namespace Ollo.Trains.Checks.Filing;

/// <summary>What the decision model reads to file a meeting: the meeting, and one project with its recent meetings.</summary>
public sealed record ProjectFit
{
    /// <summary>The meeting's gist and the start of its summary.</summary>
    public required string Meeting { get; init; }

    public required string Project { get; init; }

    /// <summary>The titles and gists of the project's last few meetings.</summary>
    public required string ProjectMeetings { get; init; }
}
