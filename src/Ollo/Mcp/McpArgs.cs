using System.Globalization;
using System.Text.Json;

namespace Ollo.Mcp;

/// <summary>A tool call's arguments, each checked as it is read: a wrong one is an <see cref="McpArgumentException"/>.</summary>
public sealed class McpArgs(JsonElement arguments)
{
    public string? Text(string name, int most)
    {
        if (!Has(name, out var value))
            return null;
        if (value.ValueKind != JsonValueKind.String)
            throw new McpArgumentException($"{name} must be a string.");
        var text = (value.GetString() ?? "").Trim();
        if (text.Length > most || text.Any(char.IsControl))
            throw new McpArgumentException(string.Create(CultureInfo.InvariantCulture, $"{name} must be at most {most} characters, on one line."));
        return text.Length == 0 ? null : text;
    }

    public string Required(string name, int most) => Text(name, most) ?? throw new McpArgumentException($"{name} is required.");

    public int Number(string name, int fallback, int least, int most)
    {
        if (!Has(name, out var value))
            return fallback;
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out var n) || n < least || n > most)
            throw new McpArgumentException(string.Create(CultureInfo.InvariantCulture, $"{name} must be a whole number from {least} to {most}."));
        return n;
    }

    public bool Flag(string name, bool fallback)
    {
        if (!Has(name, out var value))
            return fallback;
        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => throw new McpArgumentException($"{name} must be true or false."),
        };
    }

    private bool Has(string name, out JsonElement value)
    {
        value = default;
        return arguments.ValueKind == JsonValueKind.Object
            && arguments.TryGetProperty(name, out value)
            && value.ValueKind != JsonValueKind.Null;
    }
}
