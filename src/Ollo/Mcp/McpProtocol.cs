using System.Text.Json;
using System.Text.Json.Nodes;

namespace Ollo.Mcp;

/// <summary>
/// The Model Context Protocol's JSON-RPC messages that a read-only tool server needs: <c>initialize</c>, <c>ping</c>,
/// <c>tools/list</c> and <c>tools/call</c>. Stateless: no session, nothing sent unasked, so every request stands alone.
/// A notification, or a response from the client, gets no answer.
/// </summary>
public sealed class McpProtocol(McpSearch search, McpMeetingsAbout about, McpMeetingTool meeting, McpLists lists, ILogger<McpProtocol> log)
{
    /// <summary>The protocol versions this server speaks, newest first. A client asking for another gets the newest.</summary>
    public static readonly string[] Versions = ["2025-11-25", "2025-06-18", "2025-03-26"];

    public const int ParseError = -32700;
    public const int InvalidRequest = -32600;
    public const int MethodNotFound = -32601;
    public const int InvalidParams = -32602;

    private const string Instructions =
        "Read-only access to the user's meetings in Ollo: summaries, decisions, action items, open questions, their own notes "
        + "and transcripts. Start with search_meetings or recent_meetings, then get_meeting with an id. Ask for a transcript "
        + "only when the notes don't answer: it is long, and comes a page at a time. For a GitHub issue or pull request "
        + "(owner/repo#number), meetings_about gives the meetings that named it and what they said and decided there.";

    /// <summary>The answer to one message, or null when it needs none.</summary>
    public async Task<JsonObject?> Answer(JsonElement message, CancellationToken ct)
    {
        if (message.ValueKind != JsonValueKind.Object)
            return Error(id: null, InvalidRequest, "A message is one JSON-RPC object.");
        var hasId = message.TryGetProperty("id", out var idElement) && idElement.ValueKind is JsonValueKind.String or JsonValueKind.Number;
        var id = hasId ? JsonNode.Parse(idElement.GetRawText()) : null;
        if (!message.TryGetProperty("method", out var methodElement) || methodElement.ValueKind != JsonValueKind.String)
            return hasId && !message.TryGetProperty("result", out _) && !message.TryGetProperty("error", out _)
                ? Error(id, InvalidRequest, "No method.")
                : null;
        if (!hasId)
            return null;
        var parameters = message.TryGetProperty("params", out var p) ? p : default;
        return methodElement.GetString() switch
        {
            "initialize" => Result(id, Initialize(parameters)),
            "ping" => Result(id, new JsonObject()),
            "tools/list" => Result(id, new JsonObject { ["tools"] = McpToolList.Tools() }),
            "tools/call" => await Call(id, parameters, ct).ConfigureAwait(false),
            var method => Error(id, MethodNotFound, $"Ollo doesn't answer {method}."),
        };
    }

    private static JsonObject Initialize(JsonElement parameters)
    {
        var asked = parameters.ValueKind == JsonValueKind.Object
            && parameters.TryGetProperty("protocolVersion", out var v) && v.ValueKind == JsonValueKind.String
                ? v.GetString()
                : null;
        return new JsonObject
        {
            ["protocolVersion"] = Versions.Contains(asked, StringComparer.Ordinal) ? asked : Versions[0],
            ["capabilities"] = new JsonObject { ["tools"] = new JsonObject { ["listChanged"] = false } },
            ["serverInfo"] = new JsonObject { ["name"] = "ollo", ["title"] = "Ollo meetings", ["version"] = Version() },
            ["instructions"] = Instructions,
        };
    }

    private async Task<JsonObject> Call(JsonNode? id, JsonElement parameters, CancellationToken ct)
    {
        if (parameters.ValueKind != JsonValueKind.Object || !parameters.TryGetProperty("name", out var n) || n.ValueKind != JsonValueKind.String)
            return Error(id, InvalidParams, "tools/call needs a tool name.");
        var args = new McpArgs(parameters.TryGetProperty("arguments", out var a) ? a : default);
        try
        {
            var answer = n.GetString() switch
            {
                McpToolList.Search => await search.Run(args, ct).ConfigureAwait(false),
                McpToolList.About => await about.Run(args, ct).ConfigureAwait(false),
                McpToolList.Get => await meeting.Run(args, ct).ConfigureAwait(false),
                McpToolList.Actions => await lists.ActionItems(args, ct).ConfigureAwait(false),
                McpToolList.Projects => await lists.Projects(ct).ConfigureAwait(false),
                McpToolList.Recent => await lists.Recent(args, ct).ConfigureAwait(false),
                _ => null,
            };
            return answer is null ? Error(id, InvalidParams, $"No tool is called {n.GetString()}.") : Result(id, Content(answer.ToJsonString(), isError: false));
        }
        catch (McpArgumentException e)
        {
            return Result(id, Content(e.Message, isError: true));
        }
        catch (Exception e) when (e is IOException or JsonException or InvalidOperationException)
        {
            // Names the tool and what failed, never a meeting's content.
            log.LogWarning(e, "MCP tool {Tool} failed", n.GetString());
            return Result(id, Content("Ollo couldn't read that just now. Try again.", isError: true));
        }
    }

    private static JsonObject Content(string text, bool isError) =>
        new()
        {
            ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }),
            ["isError"] = isError,
        };

    private static JsonObject Result(JsonNode? id, JsonObject result) => new() { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = result };

    public static JsonObject Error(JsonNode? id, int code, string message) =>
        new()
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id,
            ["error"] = new JsonObject { ["code"] = code, ["message"] = message },
        };

    private static string Version() =>
        typeof(McpProtocol).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";
}
