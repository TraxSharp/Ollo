using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Ollo.Machines;

namespace Ollo.Summaries;

/// <summary>
/// The notes exactly as the model answers (<see cref="NotesPrompt.Schema"/>): decisions and action items with the turns
/// they cite, and the words it thinks were misheard. <see cref="ToNotes"/> makes the notes that are kept.
/// </summary>
public sealed record ModelNotes
{
    private const int MostItems = 20;

    public string Title { get; init; } = "";

    public string Gist { get; init; } = "";

    public string Summary { get; init; } = "";

    public IReadOnlyList<CitedItem> Decisions { get; init; } = [];

    public IReadOnlyList<CitedAction> ActionItems { get; init; } = [];

    public IReadOnlyList<string> Questions { get; init; } = [];

    public IReadOnlyList<string> Tags { get; init; } = [];

    public IReadOnlyList<MisheardWords> Misheard { get; init; } = [];

    /// <summary>
    /// A meeting type's extra sections, as the model wrote them: an object of lists, one per heading. Read loosely
    /// (<see cref="Sectioned"/>), since a small model may leave it out or give it another shape. Absent for General.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JsonNode? Sections { get; init; }

    /// <summary>
    /// The kept notes, each cited turn's start looked up in <paramref name="turns"/> (an unknown number is dropped), and
    /// the type's sections in its order.
    /// </summary>
    public MeetingNotes ToNotes(IReadOnlyList<Turn> turns, MeetingType? type = null)
    {
        var starts = turns.ToDictionary(t => t.Id, t => t.Start);
        Evidence Cite(IReadOnlyList<int> cited)
        {
            var known = cited.Where(starts.ContainsKey).Distinct().Order().Take(8).ToList();
            return new Evidence { Turns = known, At = known.Count > 0 ? starts[known[0]] : null };
        }

        var typed = type is { Sections.Length: > 0 } ? type : null;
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
            Type = typed?.Key,
            TypeName = typed?.Name,
            Sections = typed is null ? null : Sectioned(typed),
        };
    }

    /// <summary>
    /// The type's sections the model filled, in the type's order: a heading matched whatever its case, its points as a
    /// list of strings (or of objects with a text), or one string of lines. A section left out or empty is dropped.
    /// </summary>
    public IReadOnlyList<NoteSection> Sectioned(MeetingType type)
    {
        var given = Sections switch
        {
            JsonObject o => o.Select(p => (Name: p.Key, Node: p.Value)).ToList(),
            JsonArray a => a.OfType<JsonObject>().Select(s => (Name: Text(s["name"]) ?? "", Node: s["items"])).ToList(),
            _ => [],
        };
        var found = new List<NoteSection>();
        foreach (var section in type.Sections)
        {
            var node = given.FirstOrDefault(g => string.Equals(g.Name.Trim(), section.Name, StringComparison.OrdinalIgnoreCase)).Node;
            var items = Items(node);
            if (items.Count > 0)
                found.Add(new NoteSection { Name = section.Name, Items = items });
        }
        return found;
    }

    private static List<string> Items(JsonNode? node)
    {
        IEnumerable<string?> raw = node switch
        {
            JsonArray a => a.Select(i => i is JsonObject o ? Text(o["text"]) : Text(i)),
            JsonValue => (Text(node) ?? "").Split('\n'),
            _ => [],
        };
        return raw.Select(Point).Where(i => i.Length > 0).Take(MostItems).ToList();
    }

    /// <summary>One point, without a bullet the model may have put in front ("- ", "* ", "• ").</summary>
    private static string Point(string? raw)
    {
        var text = (raw ?? "").Trim();
        return text.Length > 1 && text[0] is '-' or '*' or '•' && text[1] == ' ' ? text[2..].Trim() : text;
    }

    private static string? Text(JsonNode? node) => node is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
}
