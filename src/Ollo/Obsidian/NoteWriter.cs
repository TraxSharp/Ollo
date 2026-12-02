using Ollo.Summaries;
using System.Globalization;
using System.Text;
using Ollo.Catalog;

namespace Ollo.Obsidian;

/// <summary>
/// Writes a meeting as an Obsidian note: properties (meeting, title, date, minutes, project as a link, the meeting type
/// unless General, tags, speakers, status), the gist, summary, the type's sections, decisions, action items as
/// checkboxes, your notes, and the transcript.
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
    /// <summary>The property naming the meeting type a summary was made as, when it isn't General.</summary>
    public const string TypeProperty = "type";

    public const string MyNotesHint = "%% Anything you write under My notes is saved with the meeting, and shown on the Ollo page. %%";

    public static string Render(NoteSource source, TimeZoneInfo zone)
    {
        var m = source.Meeting;
        // What you dismissed after the meeting isn't in the note.
        var notes = source.Summary?.Notes is { } n ? Reviewing.WithoutDismissed(n, m.Reviewed) : null;
        var sb = new StringBuilder();
        sb.Append("---\n");
        Property(sb, "meeting", m.Sha256);
        Property(sb, "title", Title(m));
        sb.Append("date: ").Append(Local(m, zone).ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture)).Append('\n');
        if (m.AudioSeconds is { } seconds)
            sb.Append("minutes: ").Append(Math.Max(1, (int)Math.Round(seconds / 60, MidpointRounding.AwayFromZero)).ToString(CultureInfo.InvariantCulture)).Append('\n');
        if (source.ProjectName is { } project)
            Property(sb, "project", $"[[{project}]]");
        if (notes?.TypeName is { } type)
            Property(sb, TypeProperty, type);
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
            Sections(sb, notes);
            Bullets(sb, "## Decisions", notes.Decisions.Select((d, i) => Decision(d, notes.EvidenceOfDecision(i))).ToList());
            if (notes.ActionItems.Count > 0)
            {
                sb.Append(ActionsHeading).Append('\n');
                var done = new HashSet<string>(m.Done, StringComparer.OrdinalIgnoreCase);
                // A "maybe" item says so beside its owner, so its task text (what a tick is matched by) stays as it is.
                foreach (var a in notes.ActionItems)
                    sb.Append(done.Contains(OneLine(a.Task)) ? "- [x] **" : "- [ ] **")
                        .Append(OneLine(Named(m, a.Owner)))
                        .Append(a.Evidence?.Maybe == true ? " (maybe)" : "")
                        .Append("**: ")
                        .Append(OneLine(a.Task))
                        .Append('\n');
                sb.Append('\n');
            }
            Bullets(sb, "## Open questions", notes.Questions);
            if (source.Summary is { } summary)
                Earlier(sb, summary);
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
        sb.Append("> [!note] ").Append(mark.Stamp()).Append('\n');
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

    /// <summary>
    /// The type's sections, under a heading of the type's name (<c>## Standup</c>), each a <c>###</c> heading with its
    /// points. <see cref="NoteImport"/> finds them by the <c>type</c> property.
    /// </summary>
    private static void Sections(StringBuilder sb, Summaries.MeetingNotes notes)
    {
        if (notes.TypeName is not { } type || notes.Sections is not { Count: > 0 } sections)
            return;
        sb.Append("## ").Append(OneLine(type)).Append('\n');
        foreach (var section in sections.Where(s => s.Items.Count > 0))
            Bullets(sb, "### " + OneLine(section.Name), section.Items);
    }

    /// <summary>A decision, with where it was made, and "maybe" when the transcript did not clearly back it up.</summary>
    private static string Decision(string text, Summaries.Evidence? evidence)
    {
        var line = OneLine(text);
        if (evidence?.At is { } at)
            line += $" [{Clock(at)}]";
        return evidence?.Maybe == true ? line + " *(maybe)*" : line;
    }

    /// <summary>What this meeting said about the project's earlier action items, and which earlier decisions it changed.</summary>
    private static void Earlier(StringBuilder sb, Summaries.MeetingSummary summary)
    {
        Bullets(sb, "## Since last time", (summary.FollowUps ?? []).Select(f =>
            string.Create(CultureInfo.InvariantCulture, $"**{OneLine(f.Owner)}**: {OneLine(f.Task)} — {f.Status.ToLowerInvariant()}{(f.Closed ? ", ticked" : "")} (from {OneLine(f.FromTitle)}, {f.FromDate:yyyy-MM-dd})")).ToList());
        Bullets(sb, "## Changes earlier decisions", (summary.Reversals ?? []).Select(r =>
            string.Create(CultureInfo.InvariantCulture, $"{OneLine(r.Decision)} — was: {OneLine(r.Earlier)} ({OneLine(r.EarlierTitle)}, {r.EarlierDate:yyyy-MM-dd})")).ToList());
    }

    private static string Clock(double seconds)
    {
        var t = TimeSpan.FromSeconds(Math.Floor(seconds));
        return string.Create(CultureInfo.InvariantCulture, $"{(int)t.TotalMinutes}:{t.Seconds:00}");
    }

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
