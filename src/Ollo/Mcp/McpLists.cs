using System.Text.Json.Nodes;
using Ollo.Catalog;

namespace Ollo.Mcp;

/// <summary><c>list_action_items</c>, <c>list_projects</c> and <c>recent_meetings</c>: lists across meetings, a page at a time.</summary>
public sealed class McpLists(McpLibrary library)
{
    /// <summary>Like the page's Action items view: open items of the meetings not archived, the user's own first, then by owner.</summary>
    public async Task<JsonObject> ActionItems(McpArgs args, CancellationToken ct)
    {
        var onlyMine = args.Flag("only_mine", fallback: false);
        var owner = args.Text("owner", 100);
        var withDone = args.Flag("include_done", fallback: false);
        var limit = args.Number("limit", 50, 1, 200);
        var offset = args.Number("offset", 0, 0, 100_000);
        var shelf = await library.Shelf(ct).ConfigureAwait(false);
        var project = args.Text("project", 200) is { } p ? shelf.Project(p).Key : null;

        var items = new List<(McpAction Action, TimelineMeeting Meeting)>();
        foreach (var m in shelf.Meetings.Where(m => !m.Archived && (project is null || string.Equals(m.ProjectKey, project, StringComparison.Ordinal))))
        {
            var read = await library.Read(shelf, m, ct).ConfigureAwait(false);
            items.AddRange(read.Actions
                .Where(a => (withDone || !a.Done) && (!onlyMine || a.Mine) && (owner is null || a.Owner.Contains(owner, StringComparison.OrdinalIgnoreCase)))
                .Select(a => (a, m)));
        }
        // Meetings are newest first; the sort is stable, so each owner's items stay newest first.
        var sorted = items.OrderBy(i => i.Action.Mine ? 0 : 1).ThenBy(i => i.Action.Owner, StringComparer.OrdinalIgnoreCase).ToList();
        var page = sorted.Skip(offset).Take(limit).Select(i =>
        {
            var item = new JsonObject { ["owner"] = i.Action.Owner, ["task"] = i.Action.Task, ["done"] = i.Action.Done };
            if (i.Action.Maybe)
                item["maybe"] = true;
            item["meeting"] = McpJson.Head(shelf, i.Meeting);
            return (JsonNode)item;
        }).ToList();
        return Page("action_items", page, sorted.Count, offset);
    }

    public async Task<JsonObject> Projects(CancellationToken ct)
    {
        var shelf = await library.Shelf(ct).ConfigureAwait(false);
        var projects = shelf.Projects.Select(p =>
        {
            var meetings = shelf.Meetings.Where(m => string.Equals(m.ProjectKey, p.Key, StringComparison.Ordinal)).ToList();
            var project = new JsonObject { ["key"] = p.Key, ["name"] = p.Name, ["meetings"] = meetings.Count };
            if (meetings.Count > 0)
                project["last_meeting"] = McpJson.Date(meetings[0]);
            if (p.Archived)
                project["archived"] = true;
            return (JsonNode)project;
        });
        return new JsonObject
        {
            ["projects"] = McpJson.Array(projects),
            ["meetings_in_no_project"] = shelf.Meetings.Count(m => m.ProjectKey is null || shelf.ProjectOf(m) is null),
        };
    }

    public async Task<JsonObject> Recent(McpArgs args, CancellationToken ct)
    {
        var withArchived = args.Flag("include_archived", fallback: false);
        var limit = args.Number("limit", 10, 1, 50);
        var offset = args.Number("offset", 0, 0, 100_000);
        var shelf = await library.Shelf(ct).ConfigureAwait(false);
        var project = args.Text("project", 200) is { } p ? shelf.Project(p).Key : null;
        var meetings = shelf.Meetings
            .Where(m => (withArchived || !m.Archived) && (project is null || string.Equals(m.ProjectKey, project, StringComparison.Ordinal)))
            .ToList();
        var page = new List<JsonNode>();
        foreach (var m in meetings.Skip(offset).Take(limit))
        {
            var read = await library.Read(shelf, m, ct).ConfigureAwait(false);
            var meeting = McpJson.Head(shelf, m);
            meeting["state"] = m.State;
            meeting["gist"] = read.Notes?.Gist;
            meeting["tags"] = McpJson.Strings(m.Tags);
            meeting["open_action_items"] = read.Actions.Count(a => !a.Done);
            page.Add(meeting);
        }
        return Page("meetings", page, meetings.Count, offset);
    }

    private static JsonObject Page(string name, List<JsonNode> page, int total, int offset)
    {
        var answer = new JsonObject { ["total"] = total, [name] = McpJson.Array(page) };
        if (offset + page.Count < total)
            answer["next_offset"] = offset + page.Count;
        return answer;
    }
}
