using System.Globalization;
using System.Text;
using Ollo.Catalog;

namespace Ollo.Obsidian;

/// <summary>
/// Writes a meeting as an Obsidian note: properties (meeting, title, date, minutes, project as a link, tags, speakers,
/// status), the gist, summary, decisions, action items as checkboxes, your notes, and the transcript.
/// </summary>
/// <remarks>
/// Deterministic: the same meeting gives the same text, so the export train offers a new version only when something
/// changed. <see cref="NoteReader"/> reads back the parts you can edit.
/// </remarks>
public static class NoteWriter
{
    /// <summary>Every meeting note carries this tag, so a vault search or Base can find them.</summary>
    public const string Tag = "meeting";

    public const string MyNotesHeading = "## My notes";
    public const string ActionsHeading = "## Action items";
    public const string MyNotesHint = "%% Anything you write under My notes is saved with the meeting, and shown on the Ollo page. %%";

    public static string Render(NoteSource source, TimeZoneInfo zone)
    {
        var m = source.Meeting;
        var notes = source.Summary?.Notes;
        var sb = new StringBuilder();
        sb.Append("---\n");
        Property(sb, "meeting", m.Sha256);
        Property(sb, "title", Title(m));
        sb.Append("date: ").Append(Local(m, zone).ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture)).Append('\n');
        if (m.AudioSeconds is { } seconds)
            sb.Append("minutes: ").Append(Math.Max(1, (int)Math.Round(seconds / 60, MidpointRounding.AwayFromZero)).ToString(CultureInfo.InvariantCulture)).Append('\n');
        if (source.ProjectName is { } project)
            Property(sb, "project", $"[[{project}]]");
        List(sb, "tags", [Tag, .. m.Tags.Where(t => !string.Equals(t, Tag, StringComparison.OrdinalIgnoreCase))]);
        List(sb, "speakers", source.Lines.Select(l => Named(m, l.Speaker)).Distinct(StringComparer.Ordinal).ToList());
        Property(sb, "status", m.Archived ? "Archived" : m.State);
        sb.Append("---\n");

        if (notes is not null && notes.Gist.Length > 0)
            sb.Append("> ").Append(OneLine(notes.Gist)).Append("\n\n");
        else
            sb.Append("> ").Append(Pending(m.State)).Append("\n\n");

        if (notes is not null)
        {
            if (notes.Summary.Trim().Length > 0)
                sb.Append("## Summary\n").Append(notes.Summary.Trim()).Append("\n\n");
            Bullets(sb, "## Decisions", notes.Decisions);
            if (notes.ActionItems.Count > 0)
            {
                sb.Append(ActionsHeading).Append('\n');
                var done = new HashSet<string>(m.Done, StringComparer.OrdinalIgnoreCase);
                foreach (var a in notes.ActionItems)
                    sb.Append(done.Contains(OneLine(a.Task)) ? "- [x] **" : "- [ ] **").Append(OneLine(Named(m, a.Owner))).Append("**: ").Append(OneLine(a.Task)).Append('\n');
                sb.Append('\n');
            }
            Bullets(sb, "## Open questions", notes.Questions);
        }

        sb.Append(MyNotesHeading).Append('\n').Append(MyNotesHint).Append('\n');
        if (!string.IsNullOrWhiteSpace(m.Notes))
            sb.Append(m.Notes.Trim().Replace("\r\n", "\n", StringComparison.Ordinal)).Append('\n');
        sb.Append('\n');

        Transcript(sb, source);
        return sb.Append('\n').ToString();
    }

    private static void Transcript(StringBuilder sb, NoteSource source)
    {
        sb.Append("## Transcript\n");
        string? speaker = null;
        var marks = new Queue<Machines.Mark>(source.Meeting.Marks.OrderBy(m => m.At));
        foreach (var line in source.Lines.Where(l => l.Text.Length > 0))
        {
            // Your notes at moments sit in the transcript where they were made, as Obsidian callouts.
            if (marks.Count > 0 && marks.Peek().At <= line.Start)
            {
                if (speaker is not null)
                    sb.Append("\n\n");
                while (marks.Count > 0 && marks.Peek().At <= line.Start)
                    Callout(sb, marks.Dequeue());
                speaker = null;
            }
            if (!string.Equals(line.Speaker, speaker, StringComparison.Ordinal))
            {
                if (speaker is not null)
                    sb.Append("\n\n");
                var t = TimeSpan.FromSeconds(Math.Floor(line.Start));
                sb.Append(CultureInfo.InvariantCulture, $"**{Named(source.Meeting, line.Speaker)}** [{(int)t.TotalMinutes}:{t.Seconds:00}] ");
                speaker = line.Speaker;
            }
            else
            {
                sb.Append(' ');
            }
            sb.Append(line.Text);
        }
        if (marks.Count > 0 && speaker is not null)
            sb.Append("\n\n");
        while (marks.Count > 0)
            Callout(sb, marks.Dequeue());
    }

    /// <summary><c>&gt; [!note] 12:34</c>, then the note's text, each line quoted.</summary>
    private static void Callout(StringBuilder sb, Machines.Mark mark)
    {
        var t = TimeSpan.FromSeconds(Math.Floor(mark.At));
        sb.Append(CultureInfo.InvariantCulture, $"> [!note] {(int)t.TotalMinutes}:{t.Seconds:00}\n");
        foreach (var text in mark.Text.Split('\n'))
            sb.Append("> ").Append(text).Append('\n');
        sb.Append('\n');
    }

    /// <summary><c>2026-11-29 10.24 Kickoff with Client X.md</c>: sorts by date in the folder, readable as a link.</summary>
    public static string FileName(TimelineMeeting m, TimeZoneInfo zone)
    {
        var name = new StringBuilder();
        // An untitled page recording is called "Recording <date time>": the stamp in front already says when.
        var shown = m.Title is null && m.FileName.StartsWith("Recording ", StringComparison.Ordinal) ? "Recording" : Title(m);
        foreach (var c in shown)
            name.Append(c is '/' or '\\' or ':' or '*' or '?' or '"' or '<' or '>' or '|' or '#' or '^' or '[' or ']' || char.IsControl(c) ? ' ' : c);
        var title = string.Join(' ', name.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (title.Length > 80)
            title = title[..80].TrimEnd();
        var stamp = Local(m, zone).ToString("yyyy-MM-dd HH.mm", CultureInfo.InvariantCulture);
        return title.Length == 0 ? $"{stamp}.md" : $"{stamp} {title}.md";
    }

    /// <summary>Each meeting's file name, made unique: a name two meetings share gets the start of each one's hash.</summary>
    public static IReadOnlyDictionary<string, string> FileNames(IEnumerable<TimelineMeeting> meetings, TimeZoneInfo zone)
    {
        var named = meetings.Select(m => (m.Sha256, Name: FileName(m, zone))).ToList();
        var shared = named.GroupBy(n => n.Name, StringComparer.OrdinalIgnoreCase).Where(g => g.Skip(1).Any()).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return named.ToDictionary(
            n => n.Sha256,
            n => shared.Contains(n.Name) ? $"{n.Name[..^3]} ({n.Sha256[..6]}).md" : n.Name,
            StringComparer.Ordinal
        );
    }

    /// <summary>A speaker label (or an action item's owner) as you named it.</summary>
    private static string Named(TimelineMeeting m, string label) => Machines.SpeakerName.For(m.SpeakerNames, label);

    public static string Title(TimelineMeeting m) => m.Title ?? Path.GetFileNameWithoutExtension(m.FileName);

    private static DateTimeOffset Local(TimelineMeeting m, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTime(m.RecordedAt ?? m.AnnouncedAt, zone);

    private static string Pending(string state) =>
        state switch
        {
            "Summarizing" => "Summarizing…",
            "SummarizeFailed" => "The summary failed; summarize it again from the Ollo page.",
            _ => "Waiting for the summary (the model server).",
        };

    private static void Bullets(StringBuilder sb, string heading, IReadOnlyList<string> items)
    {
        if (items.Count == 0)
            return;
        sb.Append(heading).Append('\n');
        foreach (var item in items)
            sb.Append("- ").Append(OneLine(item)).Append('\n');
        sb.Append('\n');
    }

    private static void Property(StringBuilder sb, string key, string value) =>
        sb.Append(key).Append(": ").Append(Quote(value)).Append('\n');

    private static void List(StringBuilder sb, string key, IReadOnlyList<string> values)
    {
        sb.Append(key).Append(":\n");
        foreach (var v in values)
            sb.Append("  - ").Append(Quote(v)).Append('\n');
    }

    /// <summary>A YAML double-quoted string.</summary>
    public static string Quote(string value) =>
        "\"" + OneLine(value).Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";

    private static string OneLine(string value) => string.Join(' ', value.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)).Trim();
}
