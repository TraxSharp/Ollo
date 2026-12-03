using Ollo.Cloud;
using Ollo.Index;
using Ollo.Summaries;

namespace Ollo.Trains.Summarize;

/// <summary>
/// The notes while they are checked against the transcript and earlier meetings. One object in the train's Memory,
/// which each checking junction adds to; <see cref="Junctions.WriteSummary"/> writes it.
/// </summary>
public sealed class Review
{
    public required string Sha256 { get; init; }

    public required MeetingNotes Notes { get; set; }

    public required int Parts { get; init; }

    public required IReadOnlyList<Turn> Turns { get; init; }

    /// <summary>The meeting's project, which earlier meetings are looked for in. Null: no follow-ups or reversals.</summary>
    public string? ProjectKey { get; init; }

    public required DateTimeOffset RecordedAt { get; init; }

    /// <summary>
    /// Where the checks' questions go: the cloud model only when the meeting's project doesn't keep it local. Each
    /// check's train runs in a scope of its own, so <see cref="Checking.Try{T}"/> carries this route into it.
    /// </summary>
    public ModelRoute Route { get; init; }

    /// <summary>The meeting's search index, once built (null without an embedding model).</summary>
    public MeetingIndex? Index { get; set; }

    public IList<FollowUp> FollowUps { get; } = [];

    public IList<Reversal> Reversals { get; } = [];

    public IList<CorrectionSuggestion> Suggestions { get; } = [];

    /// <summary>The issues and pull requests the meeting named (<see cref="Ollo.Context.MeetingReferences"/>).</summary>
    public IReadOnlyList<MeetingReference> References { get; set; } = [];

    /// <summary>The project the meeting probably belongs in, when it is in none.</summary>
    public ProjectSuggestion? SuggestedProject { get; set; }

    /// <summary>What could not be checked, and why.</summary>
    public IList<string> Skipped { get; } = [];

    /// <summary>The cited turns and the turn before each, as the summarizer read them, at most about 3000 characters.</summary>
    public string Excerpt(IEnumerable<int> cited)
    {
        var ids = cited.SelectMany(i => new[] { i - 1, i }).Where(i => i >= 1 && i <= Turns.Count).Distinct().Order();
        var text = string.Join('\n', ids.Select(i => Turns[i - 1].Line));
        return text.Length > 3000 ? text[..3000] : text;
    }
}
