using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Ollo.Obsidian;

/// <summary>
/// Reads back what you may have changed in a meeting's note: the title, date, project, tags, My notes and ticked
/// action items. Only these; everything else in the note is the app's and is written again on the next export.
/// </summary>
/// <remarks>
/// Not a YAML parser: it reads the properties the way Obsidian writes them (<c>key: value</c>, lists as <c>  - item</c>
/// lines or <c>[a, b]</c>, strings plain or quoted).
/// </remarks>
public static partial class NoteReader
{
    public static NoteEdit Read(string text, TimeZoneInfo zone)
    {
        var (lines, properties, body) = Front(text);

        string? One(string key) => properties.TryGetValue(key, out var v) && v.Count > 0 && v[0].Length > 0 ? v[0] : null;

        return new NoteEdit
        {
            Title = One("title"),
            RecordedAt = Date(One("date"), zone),
            ProjectName = One("project") is { } p ? Link.Match(p) is { Success: true } link ? link.Groups["n"].Value.Trim() : p : null,
            Tags = (properties.GetValueOrDefault("tags") ?? [])
                .Select(t => t.TrimStart('#').Trim())
                .Where(t => t.Length > 0 && !string.Equals(t, NoteWriter.Tag, StringComparison.OrdinalIgnoreCase))
                .ToList(),
            MyNotes = MyNotes(lines, body),
            Done = Done(lines, body),
        };
    }

    /// <summary>The note's lines, its properties (each a list of values), and the line its body starts at.</summary>
    public static (string[] Lines, Dictionary<string, List<string>> Properties, int Body) Front(string text)
    {
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var properties = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        var body = 0;
        if (lines.Length > 0 && string.Equals(lines[0].Trim(), "---", StringComparison.Ordinal))
        {
            string? key = null;
            for (var i = 1; i < lines.Length; i++)
            {
                var line = lines[i];
                if (string.Equals(line.Trim(), "---", StringComparison.Ordinal))
                {
                    body = i + 1;
                    break;
                }
                var item = ListItem.Match(line);
                if (item.Success && key is not null)
                {
                    properties[key].Add(Unquote(item.Groups["v"].Value));
                    continue;
                }
                var pair = Pair.Match(line);
                if (!pair.Success)
                    continue;
                key = pair.Groups["k"].Value;
                var value = pair.Groups["v"].Value.Trim();
                properties[key] = value.StartsWith('[') && value.EndsWith(']') && !value.StartsWith("[[", StringComparison.Ordinal)
                    ? value[1..^1].Split(',').Select(Unquote).Where(v => v.Length > 0).ToList()
                    : value.Length == 0 ? [] : [Unquote(value)];
            }
        }

        return (lines, properties, body);
    }

    private static DateTimeOffset? Date(string? value, TimeZoneInfo zone)
    {
        if (value is null)
            return null;
        if (DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var withOffset) && HasOffset.IsMatch(value))
            return withOffset;
        string[] formats = ["yyyy-MM-dd'T'HH:mm", "yyyy-MM-dd'T'HH:mm:ss", "yyyy-MM-dd HH:mm", "yyyy-MM-dd"];
        if (!DateTime.TryParseExact(value, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var local))
            return null;
        return new DateTimeOffset(local, zone.GetUtcOffset(local));
    }

    /// <summary>
    /// The lines of the section under the last <paramref name="heading"/> in <c>[from, end)</c>, up to the next
    /// level-2 heading. The app writes its own sections after the summary, which is free Markdown and may carry the
    /// same heading, so the last one is the app's.
    /// </summary>
    private static IEnumerable<string> Section(string[] lines, int from, int end, string heading)
    {
        var start = LastIndex(lines, from, end, heading);
        if (start < 0)
            yield break;
        for (var i = start + 1; i < end && !lines[i].StartsWith("## ", StringComparison.Ordinal); i++)
            yield return lines[i];
    }

    /// <summary>
    /// Where My notes and the transcript start: the last <c>## Transcript</c>, and the last <c>## My notes</c> before
    /// it, as <see cref="NoteImport"/> finds them. Each is -1 when the note has none.
    /// </summary>
    internal static (int MyNotes, int Transcript) Anchors(string[] lines, int body)
    {
        var transcript = LastIndex(lines, body, lines.Length, NoteImport.TranscriptHeading);
        var myNotes = LastIndex(lines, body, transcript < 0 ? lines.Length : transcript, NoteWriter.MyNotesHeading);
        return (myNotes, transcript);
    }

    internal static int LastIndex(string[] lines, int from, int end, string heading)
    {
        for (var i = end - 1; i >= from; i--)
            if (string.Equals(lines[i].TrimEnd(), heading, StringComparison.OrdinalIgnoreCase))
                return i;
        return -1;
    }

    /// <summary>
    /// Everything between My notes and the transcript: your notes may have headings of their own, so they end only at
    /// the next heading the app writes.
    /// </summary>
    private static string? MyNotes(string[] lines, int body)
    {
        var (start, transcript) = Anchors(lines, body);
        if (start < 0)
            return null;
        var end = transcript > start ? transcript : lines.Length;
        var text = Comment.Replace(string.Join('\n', lines[(start + 1)..end]), "").Trim();
        return text.Length == 0 ? null : text;
    }

    /// <summary>The ticks in the app's Action items section: the last one before My notes.</summary>
    private static List<string> Done(string[] lines, int body)
    {
        var (myNotes, transcript) = Anchors(lines, body);
        var end = myNotes >= 0 ? myNotes : transcript >= 0 ? transcript : lines.Length;
        return Section(lines, body, end, NoteWriter.ActionsHeading)
            .Select(l => TaskLine.Match(l))
            .Where(m => m.Success && m.Groups["x"].Value is "x" or "X")
            .Select(m => m.Groups["t"].Value.Trim())
            .ToList();
    }

    private static string Unquote(string value)
    {
        var v = value.Trim();
        if (v.Length >= 2 && v[0] == '"' && v[^1] == '"')
        {
            var sb = new StringBuilder();
            for (var i = 1; i < v.Length - 1; i++)
            {
                if (v[i] == '\\' && i + 1 < v.Length - 1)
                    i++;
                sb.Append(v[i]);
            }
            return sb.ToString();
        }
        if (v.Length >= 2 && v[0] == '\'' && v[^1] == '\'')
            return v[1..^1].Replace("''", "'", StringComparison.Ordinal);
        return v;
    }

    [GeneratedRegex(@"^(?<k>[A-Za-z_][\w-]*):\s?(?<v>.*)$", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Pair { get; }

    [GeneratedRegex(@"^\s+-\s+(?<v>.*)$", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ListItem { get; }

    [GeneratedRegex(@"\[\[(?<n>[^\]|#]+)(?:[#|][^\]]*)?\]\]", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Link { get; }

    [GeneratedRegex(@"(Z|[+-]\d\d:?\d\d)$", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex HasOffset { get; }

    [GeneratedRegex(@"%%.*?%%", RegexOptions.Singleline | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Comment { get; }

    [GeneratedRegex(@"^\s*-\s+\[(?<x>[ xX])\]\s+(?:\*\*[^*]*\*\*:\s*)?(?<t>.+)$", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex TaskLine { get; }
}
