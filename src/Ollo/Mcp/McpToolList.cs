using System.Text.Json.Nodes;

namespace Ollo.Mcp;

/// <summary>
/// The tools <c>tools/list</c> offers, with their input schemas. Every one only reads: none changes a meeting, and each
/// says so in its annotations.
/// </summary>
public static class McpToolList
{
    public const string Search = "search_meetings";
    public const string Get = "get_meeting";
    public const string Actions = "list_action_items";
    public const string Projects = "list_projects";
    public const string Recent = "recent_meetings";
    public const string About = "meetings_about";

    public static JsonArray Tools() =>
    [
        Tool(Search, "Search the user's meetings",
            "Finds meetings by words (and by meaning, when Ollo has an embedding model on your own model server). Returns each match's id, date, title, "
            + "project and gist, with the passages that matched. Use get_meeting with an id for the whole notes.",
            Properties(
                ("query", Prop("string", "What to look for: words, a name, a topic or a question.")),
                ("project", Prop("string", "Only meetings in this project (its name or key, from list_projects).")),
                ("limit", Prop("integer", "How many meetings, 1 to 25. Default 10.")),
                ("offset", Prop("integer", "Skip this many, for the next page. Default 0."))),
            "query"),
        Tool(About, "Meetings about an issue or pull request",
            "The meetings that named a GitHub issue or pull request (or any in a repository), newest first: date, title, project, "
            + "gist, the lines around each mention with who said them and when, and the decisions and action items that came "
            + "from those moments. Use it before asking people what a meeting already settled about the issue. get_meeting with "
            + "an id has the whole notes.",
            Properties(
                ("ref", Prop("string", "owner/repo#number, owner/repo (anything in it), repo#number, or a GitHub link to an issue or pull request.")),
                ("project", Prop("string", "Only meetings in this project (its name or key, from list_projects).")),
                ("limit", Prop("integer", "How many meetings, 1 to 25. Default 10.")),
                ("offset", Prop("integer", "Skip this many, for the next page. Default 0."))),
            "ref"),
        Tool(Get, "Read one meeting's notes",
            "A meeting's summary, decisions, action items (owner, done or not), open questions and the user's own notes. "
            + "With include_transcript, also its transcript with speaker names, a page at a time.",
            Properties(
                ("id", Prop("string", "The meeting's id (from another tool), or its first 8 or more characters.")),
                ("include_transcript", Prop("boolean", "Also return the transcript. Default false.")),
                ("transcript_offset", Prop("integer", "The first transcript line to return, for the next page. Default 0.")),
                ("transcript_limit", Prop("integer", "How many transcript lines, 1 to 1000. Default 300."))),
            "id"),
        Tool(Actions, "List open action items",
            "Action items across meetings, newest first, sorted by owner as the user named them (the user's own are owner \"You\"). "
            + "Open ones only, unless include_done. Archived meetings are left out.",
            Properties(
                ("only_mine", Prop("boolean", "Only the user's own action items. Default false.")),
                ("owner", Prop("string", "Only items whose owner's name contains this.")),
                ("project", Prop("string", "Only items from meetings in this project (its name or key).")),
                ("include_done", Prop("boolean", "Also list items ticked done. Default false.")),
                ("limit", Prop("integer", "How many items, 1 to 200. Default 50.")),
                ("offset", Prop("integer", "Skip this many, for the next page. Default 0.")))),
        Tool(Projects, "List projects",
            "The user's projects, with how many meetings each has and when the last one was.",
            Properties()),
        Tool(Recent, "List recent meetings",
            "The newest meetings first, with date, title, project, gist, tags and how many action items are still open.",
            Properties(
                ("project", Prop("string", "Only meetings in this project (its name or key).")),
                ("include_archived", Prop("boolean", "Also list archived meetings. Default false.")),
                ("limit", Prop("integer", "How many meetings, 1 to 50. Default 10.")),
                ("offset", Prop("integer", "Skip this many, for the next page. Default 0.")))),
    ];

    private static JsonObject Tool(string name, string title, string description, JsonObject properties, params string[] required)
    {
        var schema = new JsonObject { ["type"] = "object", ["properties"] = properties, ["additionalProperties"] = false };
        if (required.Length > 0)
            schema["required"] = McpJson.Strings(required);
        return new JsonObject
        {
            ["name"] = name,
            ["title"] = title,
            ["description"] = description,
            ["inputSchema"] = schema,
            ["annotations"] = new JsonObject
            {
                ["title"] = title,
                ["readOnlyHint"] = true,
                ["destructiveHint"] = false,
                ["idempotentHint"] = true,
                ["openWorldHint"] = false,
            },
        };
    }

    private static JsonObject Prop(string type, string description) => new() { ["type"] = type, ["description"] = description };

    private static JsonObject Properties(params (string Name, JsonObject Schema)[] properties)
    {
        var all = new JsonObject();
        foreach (var (name, schema) in properties)
            all[name] = schema;
        return all;
    }
}
