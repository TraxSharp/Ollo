namespace Ollo.Trains.Library;

/// <summary>One summarized meeting's notes, for Home and the Notes, Action items and Decisions views.</summary>
public sealed record MeetingNotesView
{
    public required string Sha256 { get; init; }

    public string? Gist { get; init; }

    /// <summary>Markdown.</summary>
    public string? Summary { get; init; }

    public required IReadOnlyList<string> Decisions { get; init; }

    public IReadOnlyList<DecisionView> DecisionNotes { get; init; } = [];

    public required IReadOnlyList<ActionView> ActionItems { get; init; }

    public required IReadOnlyList<string> Questions { get; init; }

    /// <summary>How many of its questions, decisions and action items you haven't kept or dismissed yet.</summary>
    public int ToReview { get; init; }

    /// <summary>Action items of the project's earlier meetings that this one talked about (done, progressed, blocked).</summary>
    public IReadOnlyList<Summaries.FollowUp> FollowUps { get; init; } = [];

    /// <summary>Decisions here that change the project's earlier ones, for Home's "Needs you" and the Decisions view.</summary>
    public IReadOnlyList<Summaries.Reversal> Reversals { get; init; } = [];

    /// <summary>The project the meeting probably belongs in, offered while it is in none (Home's "Needs you").</summary>
    public Summaries.ProjectSuggestion? SuggestedProject { get; init; }
}
