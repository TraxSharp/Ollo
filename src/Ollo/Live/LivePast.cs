using Ollo.Live.Agenda;
using Ollo.Mcp;
using Ollo.Summaries;

namespace Ollo.Live;

/// <summary>
/// What earlier meetings said about each issue and pull request they named, for the live cards ("Last discussed Nov
/// 26: decided sessions; Sam took the test"). Read from the summaries on this Mac, as <c>meetings_about</c> reads them
/// (corrected, without what you dismissed in Review), once a recording; nothing is asked of anyone.
/// </summary>
/// <remarks>
/// Meetings of a Keep-local project are left out, except for a recording filed under that same project. Meetings
/// summarized before Ollo noted the issues and pull requests they name have none.
/// </remarks>
public sealed class LivePast(McpLibrary library)
{
    /// <summary>The most earlier meetings a card shows, newest first.</summary>
    public const int MostMeetings = 3;

    /// <summary>The most decisions, and the most action items, of one earlier meeting.</summary>
    public const int MostItems = 3;

    /// <summary>For each reference's <see cref="Ollo.Context.ContextRef.Key"/>, the meetings that named it, newest first.</summary>
    /// <param name="project">The recording's project: its meetings are read even when it keeps them local.</param>
    public async Task<IReadOnlyDictionary<string, IReadOnlyList<PastMeeting>>> Load(string? project, CancellationToken ct)
    {
        var shelf = await library.Shelf(ct).ConfigureAwait(false);
        var local = shelf.Projects.Where(p => p.KeepLocal && !string.Equals(p.Key, project, StringComparison.Ordinal)).Select(p => p.Key).ToHashSet(StringComparer.Ordinal);
        var found = new Dictionary<string, List<PastMeeting>>(StringComparer.Ordinal);
        foreach (var m in shelf.Meetings.Where(m => m.ProjectKey is null || !local.Contains(m.ProjectKey)))
        {
            var read = await library.Read(shelf, m, ct).ConfigureAwait(false);
            if (read.Notes is not { } notes || read.References.Count == 0)
                continue;
            var from = new EarlierMeetingRef(m.Sha256, m.Title ?? Path.GetFileNameWithoutExtension(m.FileName), m.RecordedAt ?? m.AnnouncedAt);
            foreach (var reference in read.References)
            {
                var turns = reference.Mentions.Select(x => x.Turn).ToHashSet();
                var past = new PastMeeting
                {
                    From = from, ProjectKey = m.ProjectKey,
                    Decisions = notes.Decisions
                        .Select((d, i) => (Text: d, Evidence: notes.EvidenceOfDecision(i)))
                        .Where(d => d.Evidence?.Maybe != true && MentionNear.Close(d.Evidence, turns))
                        .Select(d => d.Text)
                        .Take(MostItems)
                        .ToList(),
                    Actions = notes.ActionItems
                        .Select((a, i) => (Item: a, Action: i < read.Actions.Count ? read.Actions[i] : null))
                        .Where(a => a.Action is { Maybe: false } && MentionNear.Close(a.Item.Evidence, turns))
                        .Select(a => new PastAction(a.Action?.Owner ?? "", a.Item.Task, a.Action?.Done == true))
                        .Take(MostItems)
                        .ToList(),
                };
                var key = reference.Ref.ToLowerInvariant();
                (found.TryGetValue(key, out var list) ? list : found[key] = []).Add(past);
            }
        }
        return found.ToDictionary(
            p => p.Key,
            p => (IReadOnlyList<PastMeeting>)p.Value.OrderByDescending(x => x.From.Date).Take(MostMeetings).ToList(),
            StringComparer.Ordinal);
    }
}
