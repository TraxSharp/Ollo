using System.Text.Json.Nodes;

namespace Ollo.Cloud;

/// <summary>
/// An answer's JSON schema in the strict form the cloud APIs enforce (Anthropic's structured outputs, OpenAI's strict
/// <c>json_schema</c>): every object closed (<c>additionalProperties: false</c>) with all its properties required, and
/// the number and length bounds neither takes removed. Ollo reads answers loosely, so nothing it relies on is lost.
/// </summary>
public static class CloudSchema
{
    private static readonly string[] Unsupported =
    [
        "minimum", "maximum", "exclusiveMinimum", "exclusiveMaximum", "multipleOf", "minLength", "maxLength", "minItems", "maxItems", "uniqueItems",
    ];

    public static JsonObject Strict(JsonObject schema)
    {
        var copy = schema.DeepClone().AsObject();
        Close(copy);
        return copy;
    }

    private static void Close(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject o:
                foreach (var key in Unsupported)
                    o.Remove(key);
                if (o["properties"] is JsonObject properties)
                {
                    o["additionalProperties"] = false;
                    o["required"] = new JsonArray([.. properties.Select(p => (JsonNode)p.Key)]);
                    foreach (var (_, child) in properties)
                        Close(child);
                }
                foreach (var key in new[] { "items", "anyOf", "allOf", "$defs" })
                    Close(o[key]);
                break;
            case JsonArray a:
                foreach (var child in a)
                    Close(child);
                break;
        }
    }
}
