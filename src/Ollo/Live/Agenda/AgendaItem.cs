namespace Ollo.Live.Agenda;

/// <summary>One item of the live agenda (<see cref="LiveAgendaView"/>).</summary>
public sealed record AgendaItem
{
    /// <summary>Unique within the recording, stable while it lasts: what <c>POST /live/{id}/agenda/{item}</c> names.</summary>
    public required string Id { get; init; }

    /// <summary><c>question</c>, <c>brief</c>, <c>action</c>, <c>decision</c>, <c>section</c>, <c>recall</c>, <c>reversal</c> or <c>context</c>.</summary>
    public required string Kind { get; init; }

    /// <summary>
    /// What it is: the lines it was raised in (question, action, decision, section), the Brief's task (brief), or the
    /// earlier decision or action item (recall, reversal).
    /// </summary>
    public required string Text { get; init; }

    /// <summary>Seconds from Record where it came up; null for a Brief item not mentioned yet.</summary>
    public double? At { get; init; }

    /// <summary>
    /// question: <c>Open</c>, <c>Answered</c> or <c>Dropped</c>. brief: <c>Open</c>, <c>Done</c>, <c>Progressed</c> or
    /// <c>Blocked</c>. action: <c>Pending</c> (not asked yet), <c>You</c>, <c>SomeoneElse</c> or <c>Unclear</c>.
    /// decision, section, recall: <c>Found</c>. reversal: <c>Reverses</c>. context: <c>Looking</c>, <c>Found</c> or
    /// <c>Missing</c> (no source knows it) <c>Local</c> (not looked up: the project keeps its meetings on this Mac) or <c>Suggested</c> (recognised from what was said; looked up once you confirm it).
    /// </summary>
    public required string Status { get; init; }

    /// <summary>Seconds from Record where the status last changed (a question answered, a Brief item done); else null.</summary>
    public double? StatusAt { get; init; }

    /// <summary>brief: who owns the task, as the earlier meeting says.</summary>
    public string? Owner { get; init; }

    /// <summary>section: the section's name.</summary>
    public string? Section { get; init; }

    /// <summary>brief, recall, reversal: the earlier meeting it is from.</summary>
    public EarlierMeetingRef? From { get; init; }

    /// <summary>recall, reversal: the lines said now that brought it up.</summary>
    public string? Now { get; init; }

    /// <summary>How sure the check that made or last moved it was, 0 to 1; 1 for a Brief item not checked yet.</summary>
    public required double Probability { get; init; }

    /// <summary>You kept it (<c>y</c>). Dismissed ones (<c>n</c>) are not sent at all.</summary>
    public required bool Kept { get; init; }

    /// <summary>context: each source's view of the issue or pull request, side by side; null while they're asked.</summary>
    public Ollo.Context.ContextCard? Card { get; init; }

    /// <summary>
    /// context: the answer the meeting seems to have settled for a source's waiting question (the option agreed on, or
    /// the words that answer it), for you to send or not; null when there's none, or the question has changed since.
    /// </summary>
    public Ollo.Context.ContextSuggestion? Suggestion { get; init; }

    /// <summary>context: the live working sessions on it a meeting may join; empty when none.</summary>
    public IReadOnlyList<Ollo.Context.CardSession> Sessions { get; init; } = [];

    /// <summary>context: the last question asked about it in the meeting ("did that fix pass CI?"), answered from its sources then.</summary>
    public Ollo.Context.ContextReply? Reply { get; init; }

    /// <summary>context: earlier meetings that named it, newest first, with what they decided and who took what on there.</summary>
    public IReadOnlyList<PastMeeting> Past { get; init; } = [];

    /// <summary>action, decision: where you filed it (an issue, a comment, an idea…), each with its link; empty until you do.</summary>
    public IReadOnlyList<Ollo.Context.FiledWork> Filed { get; init; } = [];
}
