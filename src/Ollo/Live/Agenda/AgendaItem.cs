namespace Ollo.Live.Agenda;

/// <summary>One item of the live agenda (<see cref="LiveAgendaView"/>).</summary>
public sealed record AgendaItem
{
    /// <summary>Unique within the recording, stable while it lasts: what <c>POST /live/{id}/agenda/{item}</c> names.</summary>
    public required string Id { get; init; }

    /// <summary><c>question</c>, <c>brief</c>, <c>action</c>, <c>decision</c>, <c>section</c>, <c>recall</c> or <c>reversal</c>.</summary>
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
    /// decision, section, recall: <c>Found</c>. reversal: <c>Reverses</c>.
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
}
