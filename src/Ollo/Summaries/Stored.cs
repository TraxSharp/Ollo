using System.Text.Json;

namespace Ollo.Summaries;

/// <summary>Reads a summary file the Summarize train wrote; null when there is none (or it does not parse).</summary>
public static class Stored
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = false,
        RespectRequiredConstructorParameters = false,
    };

    public static async Task<MeetingSummary?> Read(string path, CancellationToken ct)
    {
        if (!File.Exists(path))
            return null;
        try
        {
            var stream = File.OpenRead(path);
            await using (stream.ConfigureAwait(false))
                return await JsonSerializer.DeserializeAsync<MeetingSummary>(stream, Json, ct).ConfigureAwait(false);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>A tag as the page and Obsidian keep it: lowercase, words joined by hyphens, at most 30 characters.</summary>
    public static string? Tag(string raw)
    {
        var words = new string(raw.Trim().TrimStart('#').ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray())
            .Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var tag = string.Join('-', words);
        if (tag.Length > 30)
            tag = tag[..30].TrimEnd('-');
        return tag.Length == 0 ? null : tag;
    }
}
