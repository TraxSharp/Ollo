namespace Ollo.Summaries;

/// <summary>
/// The notes exactly as the model answers (<see cref="NotesPrompt.Schema"/>): decisions and action items with the turns
/// they cite, and the words it thinks were misheard. <see cref="ToNotes"/> makes the notes that are kept.
/// </summary>
public sealed record ModelNotes
{
    public string Title { get; init; } = "";

    public string Gist { get; init; } = "";

    public string Summary { get; init; } = "";

    public IReadOnlyList<CitedItem> Decisions { get; init; } = [];

    public IReadOnlyList<CitedAction> ActionItems { get; init; } = [];

    public IReadOnlyList<string> Questions { get; init; } = [];

    public IReadOnlyList<string> Tags { get; init; } = [];

    public IReadOnlyList<MisheardWords> Misheard { get; init; } = [];

    /// <summary>The kept notes, each cited turn's start looked up in <paramref name="turns"/> (an unknown number is dropped).</summary>
    public MeetingNotes ToNotes(IReadOnlyList<Turn> turns)
    {
        var starts = turns.ToDictionary(t => t.Id, t => t.Start);
        Evidence Cite(IReadOnlyList<int> cited)
        {
            var known = cited.Where(starts.ContainsKey).Distinct().Order().Take(8).ToList();
            return new Evidence { Turns = known, At = known.Count > 0 ? starts[known[0]] : null };
        }

        return new MeetingNotes
        {
            Title = string.IsNullOrWhiteSpace(Title) ? null : Title.Trim(),
            Gist = Gist,
            Summary = Summary,
            Decisions = Decisions.Select(d => d.Text).ToList(),
            DecisionEvidence = Decisions.Select(d => Cite(d.Turns)).ToList(),
            ActionItems = ActionItems.Select(a => new ActionItem { Owner = a.Owner, Task = a.Task, Evidence = Cite(a.Turns) }).ToList(),
            Questions = Questions,
            Tags = Tags,
            Misheard = Misheard.Where(m => starts.ContainsKey(m.Turn)).ToList(),
        };
    }
}
