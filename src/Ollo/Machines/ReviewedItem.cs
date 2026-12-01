using System.ComponentModel.DataAnnotations;

namespace Ollo.Machines;

/// <summary>
/// One of a summary's items you looked at after the meeting: a question, a decision or an action item, kept or
/// dismissed. Matched by its text. A dismissed one is left out of the notes, the Obsidian note, the brief before the
/// project's next meeting and the follow-ups.
/// </summary>
public sealed record ReviewedItem
{
    /// <summary>"question", "decision" or "action".</summary>
    [MaxLength(10)]
    public string Kind { get; init; } = "";

    [MaxLength(EntryLimits.Mark)]
    public string Text { get; init; } = "";

    public bool Keep { get; init; }
}
