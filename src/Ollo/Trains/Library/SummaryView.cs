namespace Ollo.Trains.Library;

public sealed record SummaryView
{
    /// <summary>False until the meeting has been summarized.</summary>
    public required bool Ready { get; init; }

    public string? Gist { get; init; }

    /// <summary>Markdown.</summary>
    public string? Summary { get; init; }

    /// <summary>The key of the meeting type the summary was made as; null: General, or a summary from before types.</summary>
    public string? Type { get; init; }

    /// <summary>That type's name, when it isn't General.</summary>
    public string? TypeName { get; init; }

    /// <summary>The type's extra sections that have something in them (the model's summary, not checked against the transcript).</summary>
    public IReadOnlyList<Summaries.NoteSection> Sections { get; init; } = [];

    public required IReadOnlyList<string> Decisions { get; init; }

    /// <summary>The decisions with where they were made and whether they are "maybe", in the same order.</summary>
    public IReadOnlyList<DecisionView> DecisionNotes { get; init; } = [];

    public required IReadOnlyList<ActionItemView> ActionItems { get; init; }

    public required IReadOnlyList<string> Questions { get; init; }

    public string? Model { get; init; }

    /// <summary><c>cloud</c> when the opt-in cloud model wrote the notes, else <c>local</c> (or null for notes not written by a model).</summary>
    public string? Where { get; init; }

    /// <summary>The cloud provider that wrote them (Claude, OpenAI, a host), when <see cref="Where"/> is cloud.</summary>
    public string? Provider { get; init; }

    public DateTimeOffset? MadeAt { get; init; }

    /// <summary>Open action items from the project's earlier meetings that this one talked about.</summary>
    public IReadOnlyList<Summaries.FollowUp> FollowUps { get; init; } = [];

    /// <summary>Decisions here that change the project's earlier ones.</summary>
    public IReadOnlyList<Summaries.Reversal> Reversals { get; init; } = [];

    /// <summary>The summarizer's title for the meeting, offered while it has none of yours.</summary>
    public string? SuggestedTitle { get; init; }

    /// <summary>The project the meeting probably belongs in, offered while it is in none.</summary>
    public Summaries.ProjectSuggestion? SuggestedProject { get; init; }

    /// <summary>The items you kept or dismissed after the meeting (all items are listed above, dismissed ones too).</summary>
    public IReadOnlyList<Machines.ReviewedItem> Reviewed { get; init; } = [];

    /// <summary>What the decision model could not check when the summary was made.</summary>
    public IReadOnlyList<string> Skipped { get; init; } = [];
}
