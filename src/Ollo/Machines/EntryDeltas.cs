using System.Text.Json;
using System.Text.Json.Nodes;
using Ollo.Summaries;

namespace Ollo.Machines;

/// <summary>
/// The entry's reductions that change one item of a list (a tick, a review, notes added, tags suggested). Each is
/// applied to the context as it is stored when the trigger lands, not to a copy read earlier, so two of them at once
/// both stick. The rule vocabulary has no list operations, so each is a named custom reduction.
/// </summary>
public static class EntryDeltas
{
    public const string TickDoneName = "entry:tick-done";
    public const string ReviewName = "entry:review";
    public const string AddMarksName = "entry:add-marks";
    public const string AutoTagName = "entry:auto-tag";
    public const string ForgetName = "entry:forget";
    public const string RecordFiledName = "entry:record-filed";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = false,
        RespectRequiredConstructorParameters = false,
    };

    /// <summary>Ticks or unticks one action item; the same text in any case is one item.</summary>
    public static JsonObject TickDone(JsonObject context, JsonNode? input)
    {
        var tick = Read<TickDoneInput>(input);
        var done = (Read<EntryContext>(context).Done ?? [])
            .Where(d => !string.Equals(d, tick.Task, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (tick.Done)
            done.Add(tick.Task);
        return With(context, "done", done);
    }

    /// <summary>Replaces the choice made for one item (same kind, same text) with this one, or forgets it.</summary>
    public static JsonObject Review(JsonObject context, JsonNode? input)
    {
        var item = Read<SetReviewedInput>(input);
        var reviewed = (Read<EntryContext>(context).Reviewed ?? [])
            .Where(r => !(string.Equals(r.Kind, item.Kind, StringComparison.Ordinal) && Reviewing.Same(r.Text, item.Text)))
            .ToList();
        if (item.Keep is { } keep)
            reviewed.Add(new ReviewedItem { Kind = item.Kind, Text = item.Text, Keep = keep });
        return With(context, "reviewed", reviewed);
    }

    /// <summary>Adds one filed item to the ones there; the same item filed again to the same source replaces its record.</summary>
    public static JsonObject RecordFiled(JsonObject context, JsonNode? input)
    {
        var item = Read<RecordFiledInput>(input).Filed;
        var filed = (Read<EntryContext>(context).Filed ?? [])
            .Where(f => !(string.Equals(f.Kind, item.Kind, StringComparison.Ordinal) && Reviewing.Same(f.Text, item.Text) && string.Equals(f.Source, item.Source, StringComparison.Ordinal)))
            .ToList();
        filed.Add(item);
        return With(context, "filed", filed);
    }

    /// <summary>Adds notes at moments to the ones there (one already there is not added twice), in time order.</summary>
    public static JsonObject AddMarks(JsonObject context, JsonNode? input)
    {
        var given = Read<AddMarksInput>(input).Marks;
        var marks = (Read<EntryContext>(context).Marks ?? []).Concat(given).Distinct().OrderBy(m => m.At).ToList();
        return With(context, "marks", marks);
    }

    /// <summary>
    /// Adds the suggested tags never suggested before, up to <see cref="EntryLimits.Tags"/>, and records them, so a tag
    /// you removed is not added again.
    /// </summary>
    public static JsonObject AutoTag(JsonObject context, JsonNode? input)
    {
        var entry = Read<EntryContext>(context);
        var autoTagged = entry.AutoTagged ?? [];
        var seen = new HashSet<string>(autoTagged, StringComparer.OrdinalIgnoreCase);
        var fresh = Read<AutoTagInput>(input).Suggested.Where(seen.Add).ToList();
        if (fresh.Count == 0)
            return (JsonObject)context.DeepClone();
        var have = new HashSet<string>(entry.Tags, StringComparer.OrdinalIgnoreCase);
        var tags = entry.Tags.Concat(fresh.Where(t => !have.Contains(t))).Take(EntryLimits.Tags).ToList();
        var next = With(context, "tags", tags);
        next["autoTagged"] = JsonSerializer.SerializeToNode<List<string>>([.. autoTagged, .. fresh], Json);
        return next;
    }

    /// <summary>Keeps only the entry's key: title, notes, tags, marks, speaker names, ticks, reviews and what was filed all go.</summary>
    public static JsonObject Forget(JsonObject context, JsonNode? input) =>
        new() { ["sha256"] = context["sha256"]?.DeepClone(), ["tags"] = new JsonArray() };

    private static T Read<T>(JsonNode? node)
        where T : new() => node is null ? new T() : node.Deserialize<T>(Json) ?? new T();

    private static JsonObject With<T>(JsonObject context, string field, List<T> value)
    {
        var next = (JsonObject)context.DeepClone();
        next[field] = JsonSerializer.SerializeToNode(value, Json);
        return next;
    }
}
