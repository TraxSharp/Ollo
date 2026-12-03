namespace Ollo.Summaries;

/// <summary>The summary as kept in <c>summaries/&lt;sha256&gt;.json</c>: the notes, and how they were made.</summary>
public sealed record MeetingSummary
{
    public required MeetingNotes Notes { get; init; }

    public required string Model { get; init; }

    /// <summary><c>cloud</c> when the opt-in cloud model wrote it, <c>local</c> when the model server here did; null before either was recorded (local).</summary>
    public string? Where { get; init; }

    /// <summary>The cloud provider that wrote it (Claude, OpenAI, a host), when <see cref="Where"/> is cloud.</summary>
    public string? Provider { get; init; }

    /// <summary>How many parts the transcript was summarized in (1 unless it was too long for one call).</summary>
    public required int Parts { get; init; }

    public required DateTimeOffset MadeAt { get; init; }

    /// <summary>Open action items from earlier meetings of the project that this one talked about. Null before follow-ups.</summary>
    public IReadOnlyList<FollowUp>? FollowUps { get; init; }

    /// <summary>Decisions here that change earlier ones of the project. Null before reversals were looked for.</summary>
    public IReadOnlyList<Reversal>? Reversals { get; init; }

    /// <summary>Correction rules worth adding, checked against the line they came from. Null before suggestions.</summary>
    public IReadOnlyList<CorrectionSuggestion>? Suggestions { get; init; }

    /// <summary>The project the decision model thinks the meeting belongs in, when it had none. Null: no suggestion.</summary>
    public ProjectSuggestion? SuggestedProject { get; init; }

    /// <summary>
    /// The issues and pull requests the meeting named, with the turns that named them (no model). Kept for every meeting,
    /// Keep-local ones too: it stays here. Null before references were looked for.
    /// </summary>
    public IReadOnlyList<MeetingReference>? References { get; init; }

    /// <summary>What the decision model could not check, when it was not available (the notes are kept anyway).</summary>
    public IReadOnlyList<string>? Skipped { get; init; }
}
