using System.Text.Json.Nodes;
using Ollo.Summaries;

namespace Ollo.Mcp;

/// <summary>
/// <c>meetings_about</c>: the meetings that named an issue or pull request (or any in a repository), newest first, each
/// with the lines around every mention and the decisions and action items that came from there: those whose cited turns
/// are within <see cref="Near"/> turns of a mention. References are found when a meeting is summarized
/// (<see cref="Ollo.Context.MeetingReferences"/>), so one summarized before that names none.
/// </summary>
public sealed class McpMeetingsAbout(McpLibrary library)
{
    /// <summary>How many turns either side of a mention an item's cited turns may be, to count as said about it.</summary>
    public const int Near = 2;

    /// <summary>The most mentions shown for one meeting; the count says how many there were.</summary>
    private const int MostMentions = 5;

    public async Task<JsonObject> Run(McpArgs args, CancellationToken ct)
    {
        var query = McpRefQuery.Parse(args.Required("ref", 300));
        var limit = args.Number("limit", 10, 1, 25);
        var offset = args.Number("offset", 0, 0, 10_000);
        var shelf = await library.Shelf(ct).ConfigureAwait(false);
        var project = args.Text("project", 200) is { } p ? shelf.Project(p).Key : null;

        var page = new List<JsonNode>();
        var total = 0;
        foreach (var m in shelf.Meetings.Where(m => project is null || string.Equals(m.ProjectKey, project, StringComparison.Ordinal)))
        {
            var read = await library.Read(shelf, m, ct).ConfigureAwait(false);
            var named = read.References.Where(r => query.Matches(r.Ref)).ToList();
            if (named.Count == 0)
                continue;
            total++;
            if (total > offset && page.Count < limit)
                page.Add(Meeting(shelf, read, named));
        }
        var answer = new JsonObject { ["ref"] = query.ToString(), ["total"] = total, ["meetings"] = McpJson.Array(page) };
        if (offset + page.Count < total)
            answer["next_offset"] = offset + page.Count;
        if (total == 0)
            answer["note"] = "No meeting named it. A meeting's issues and pull requests are noted when it is summarized: by the "
                + "repositories Ollo's connections know, or written in full (owner/repo#number). Meetings summarized before "
                + "Ollo noted them name none. search_meetings looks for the words instead.";
        return answer;
    }

    private static JsonObject Meeting(McpShelf shelf, McpMeeting read, IReadOnlyList<MeetingReference> named)
    {
        var mentions = named.SelectMany(r => r.Mentions.Select(x => (r.Ref, Mention: x))).OrderBy(x => x.Mention.At).ToList();
        var turns = mentions.Select(x => x.Mention.Turn).ToHashSet();
        var meeting = McpJson.Head(shelf, read.Meeting);
        meeting["gist"] = read.Notes?.Gist;
        meeting["refs"] = McpJson.Strings(named.Select(r => r.Ref));
        meeting["mention_count"] = mentions.Count;
        meeting["mentions"] = McpJson.Array(mentions.Take(MostMentions).Select(x => (JsonNode)new JsonObject
        {
            ["ref"] = x.Ref,
            ["at"] = McpJson.Stamp(x.Mention.At),
            ["said"] = x.Mention.Said,
            ["lines"] = McpJson.Strings(x.Mention.Lines),
        }));
        if (read.Notes is { } notes)
        {
            meeting["decisions"] = McpJson.Array(notes.Decisions
                .Select((d, i) => (Text: d, Evidence: notes.EvidenceOfDecision(i)))
                .Where(d => Close(d.Evidence, turns))
                .Select(d => Item(d.Text, d.Evidence)));
            meeting["action_items"] = McpJson.Array(notes.ActionItems
                .Select((a, i) => (Item: a, Action: i < read.Actions.Count ? read.Actions[i] : null))
                .Where(a => a.Action is not null && Close(a.Item.Evidence, turns))
                .Select(a =>
                {
                    var item = Item(a.Item.Task, a.Item.Evidence);
                    item["owner"] = a.Action?.Owner;
                    item["done"] = a.Action?.Done;
                    return item;
                }));
        }
        return meeting;
    }

    /// <summary>Whether an item's cited turns are within <see cref="Near"/> of a mention.</summary>
    private static bool Close(Evidence? evidence, IReadOnlySet<int> mentioned) =>
        evidence is { Turns.Count: > 0 } e && e.Turns.Any(t => mentioned.Any(m => Math.Abs(t - m) <= Near));

    private static JsonObject Item(string text, Evidence? evidence)
    {
        var item = new JsonObject { ["text"] = text };
        if (evidence?.At is { } at)
            item["at"] = McpJson.Stamp(at);
        if (evidence?.Maybe == true)
            item["maybe"] = true;
        return item;
    }
}
