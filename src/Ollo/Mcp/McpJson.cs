using System.Globalization;
using System.Text.Json.Nodes;
using Ollo.Catalog;

namespace Ollo.Mcp;

/// <summary>The pieces every tool's answer is made of, in the same shape everywhere.</summary>
public static class McpJson
{
    /// <summary>A meeting's id, date, title and project (and "archived" when it is).</summary>
    public static JsonObject Head(McpShelf shelf, TimelineMeeting m)
    {
        var head = new JsonObject
        {
            ["id"] = m.Sha256,
            ["date"] = Date(m),
            ["title"] = Title(m),
            ["project"] = shelf.ProjectOf(m),
        };
        if (m.Archived)
            head["archived"] = true;
        return head;
    }

    /// <summary>When it was recorded (or arrived, when that isn't known), to the minute, with its offset.</summary>
    public static string Date(TimelineMeeting m) =>
        (m.RecordedAt ?? m.AnnouncedAt).ToString("yyyy-MM-dd'T'HH:mmzzz", CultureInfo.InvariantCulture);

    public static string Title(TimelineMeeting m) => m.Title ?? Path.GetFileNameWithoutExtension(m.FileName);

    /// <summary>Seconds into the recording as m:ss.</summary>
    public static string Stamp(double seconds)
    {
        var t = TimeSpan.FromSeconds(double.IsFinite(seconds) ? Math.Clamp(Math.Floor(seconds), 0, 366d * 24 * 3600) : 0);
        return string.Create(CultureInfo.InvariantCulture, $"{(int)t.TotalMinutes}:{t.Seconds:00}");
    }

    /// <summary>The text on one line, cut to about <paramref name="most"/> characters around <paramref name="at"/>.</summary>
    public static string Clip(string text, int most, int at = 0)
    {
        var flat = string.Join(' ', text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)).Trim();
        if (flat.Length <= most)
            return flat;
        var from = Math.Clamp(at - most / 3, 0, flat.Length - most);
        return (from > 0 ? "…" : "") + flat.Substring(from, most) + (from + most < flat.Length ? "…" : "");
    }

    public static JsonArray Array(IEnumerable<JsonNode?> items) => new([.. items]);

    public static JsonArray Strings(IEnumerable<string> items) => new([.. items.Select(s => (JsonNode?)JsonValue.Create(s))]);
}
