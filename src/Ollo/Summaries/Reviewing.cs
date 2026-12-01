using Ollo.Machines;

namespace Ollo.Summaries;

/// <summary>
/// The summary's items you dismissed after the meeting (<see cref="ReviewedItem"/>), taken out of its notes wherever
/// they are read: the page's Notes, Decisions and Action items, the Obsidian note, the brief, the follow-ups.
/// </summary>
public static class Reviewing
{
    public const string Question = "question";
    public const string Decision = "decision";
    public const string Action = "action";

    public static bool IsKind(string kind) => kind is Question or Decision or Action;

    /// <summary>The notes without what was dismissed; the same notes when nothing was.</summary>
    public static MeetingNotes WithoutDismissed(MeetingNotes notes, IReadOnlyList<ReviewedItem> reviewed)
    {
        if (!reviewed.Any(r => !r.Keep))
            return notes;
        var keep = new List<int>();
        for (var i = 0; i < notes.Decisions.Count; i++)
            if (!Dismissed(reviewed, Decision, notes.Decisions[i]))
                keep.Add(i);
        return notes with
        {
            Decisions = keep.Select(i => notes.Decisions[i]).ToList(),
            DecisionEvidence = notes.DecisionEvidence is { } evidence ? keep.Where(i => i < evidence.Count).Select(i => evidence[i]).ToList() : null,
            ActionItems = notes.ActionItems.Where(a => !Dismissed(reviewed, Action, a.Task)).ToList(),
            Questions = notes.Questions.Where(q => !Dismissed(reviewed, Question, q)).ToList(),
        };
    }

    /// <summary>How many of the notes' items are still to be kept or dismissed.</summary>
    public static int ToReview(MeetingNotes notes, IReadOnlyList<ReviewedItem> reviewed) =>
        notes.Decisions.Count(d => !Seen(reviewed, Decision, d))
        + notes.ActionItems.Count(a => !Seen(reviewed, Action, a.Task))
        + notes.Questions.Count(q => !Seen(reviewed, Question, q));

    public static bool Same(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    private static bool Dismissed(IReadOnlyList<ReviewedItem> reviewed, string kind, string text) =>
        reviewed.Any(r => !r.Keep && string.Equals(r.Kind, kind, StringComparison.Ordinal) && Same(r.Text, text));

    private static bool Seen(IReadOnlyList<ReviewedItem> reviewed, string kind, string text) =>
        reviewed.Any(r => string.Equals(r.Kind, kind, StringComparison.Ordinal) && Same(r.Text, text));
}
