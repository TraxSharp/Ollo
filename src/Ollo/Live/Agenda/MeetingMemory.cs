using System.Globalization;
using System.Text;
using Ollo.Context;

namespace Ollo.Live.Agenda;

/// <summary>
/// The meeting so far, in short, for the live checks to read beside the newest lines (<see cref="LiveChecks"/>): the
/// latest "so far", the issues and pull requests in play with what their sources say, and the decisions, action items
/// and questions on the agenda. No model: it is written from the agenda each tick, and lives with it.
/// </summary>
/// <remarks>
/// Bounded to <see cref="Most"/> characters, newest first in each part; when it would be longer, each part keeps
/// fewer items. Dismissed items are left out, because you said they aren't so; nothing else you keep or dismiss
/// changes it, and nothing is learned from either.
/// </remarks>
internal static class MeetingMemory
{
    /// <summary>The most characters the memory takes.</summary>
    public const int Most = 1600;

    /// <summary>The most characters of one item's text.</summary>
    public const int MostItem = 160;

    /// <summary>The most items of each part, before it has to shrink to fit.</summary>
    public const int MostPerPart = 6;

    /// <summary>The most attendees named.</summary>
    private const int MostAttendees = 12;

    /// <summary>How many items each part keeps, tried in turn until the memory fits.</summary>
    private static readonly int[] Shrinking = [MostPerPart, 4, 2, 1];

    /// <summary>The most details of one source's view of a reference.</summary>
    private const int MostNotes = 3;

    /// <summary>What the text starts with, so a model reading it knows what it is for.</summary>
    public const string Heading = "The meeting so far (context only: the questions are about the newest lines).";

    /// <summary>The memory, or null when there is nothing in it yet.</summary>
    /// <param name="entries">The agenda's items that aren't dismissed, oldest first.</param>
    /// <param name="sections">The meeting type's sections, in order.</param>
    /// <param name="gist">The latest "so far" of the whole meeting, if there is one.</param>
    /// <param name="project">The recording's project: only its own earlier meetings' past goes in (the model is routed for it).</param>
    /// <param name="before">What was known before anyone spoke: the calendar event, and what waits on you about the meeting's repositories.</param>
    public static string? Write(IReadOnlyList<AgendaEntry> entries, IReadOnlyList<string> sections, string? gist, string? project = null, MeetingBefore? before = null)
    {
        string? text = null;
        foreach (var most in Shrinking)
        {
            text = Text(entries, sections, gist, project, before ?? MeetingBefore.None, most);
            if (text is null || text.Length <= Most)
                return text;
        }
        return text is null ? null : text[..(Most - 1)] + "…";
    }

    private static string? Text(IReadOnlyList<AgendaEntry> entries, IReadOnlyList<string> sections, string? gist, string? project, MeetingBefore before, int most)
    {
        var text = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(gist))
            text.Append("So far: ").Append(Short(gist.Replace('\n', ' '), MostItem * 2)).Append('\n');
        Part(text, "Issues and pull requests named", Newest(entries, AgendaKinds.Context, most, e => e.Status is not AgendaKinds.Suggested), e => Reference(e, project));
        Part(text, "Decisions", Newest(entries, AgendaKinds.Decision, most), e => Said(e));
        Part(text, "Action items", Newest(entries, AgendaKinds.Action, most), e => Said(e) + Owner(e.Status));
        Part(text, "Open questions", Newest(entries, AgendaKinds.Question, most, e => e.Status is AgendaKinds.Open), e => Said(e));
        Part(text, "Questions answered or dropped", Newest(entries, AgendaKinds.Question, most, e => e.Status is not AgendaKinds.Open), e => $"{Said(e)} ({e.Status.ToLowerInvariant()})");
        var covered = sections.Where(s => entries.Any(e => e.Kind is AgendaKinds.Section && string.Equals(e.Section, s, StringComparison.Ordinal))).ToList();
        if (covered.Count > 0)
            text.Append("Sections spoken to: ").AppendJoin(", ", covered).Append('\n');
        if (before.Event is { } meeting)
        {
            text.Append("Calendar event: ").Append(Short(meeting.Title, MostItem));
            if (meeting.Attendees.Count > 0)
                text.Append(", with ").AppendJoin(", ", meeting.Attendees.Take(MostAttendees)).Append(meeting.Attendees.Count > MostAttendees ? string.Create(CultureInfo.InvariantCulture, $" and {meeting.Attendees.Count - MostAttendees} more") : "");
            text.Append('\n');
        }
        Part(text, "Waiting on you before the meeting", before.Waiting.Take(most).ToList(), Waiting);
        Part(text, "Open action items from earlier meetings", Newest(entries, AgendaKinds.Brief, most, e => e.Status is AgendaKinds.Open).AsEnumerable().Reverse().ToList(),
            OpenItem);
        return text.Length == 0 ? null : Heading + "\n" + text.ToString().TrimEnd('\n');
    }

    private static List<AgendaEntry> Newest(IReadOnlyList<AgendaEntry> entries, string kind, int most, Func<AgendaEntry, bool>? also = null) =>
        entries.Where(e => string.Equals(e.Kind, kind, StringComparison.Ordinal) && (also is null || also(e))).Reverse().Take(most).ToList();

    private static void Part<T>(StringBuilder text, string name, List<T> items, Func<T, string> line)
    {
        if (items.Count == 0)
            return;
        text.Append(name).Append(":\n");
        foreach (var item in items)
            text.Append("- ").Append(line(item)).Append('\n');
    }

    private static string Said(AgendaEntry e) => (e.At is { } at ? Stamp(at) + " " : "") + Short(e.Text, MostItem);

    private static string Owner(string status) =>
        status switch
        {
            "You" => " (taken on by You)",
            "SomeoneElse" => " (taken on by someone on the call)",
            _ => "",
        };

    /// <summary>An open action item of the project's earlier meetings: whose, what, and which meeting agreed it.</summary>
    private static string OpenItem(AgendaEntry e)
    {
        var line = new StringBuilder();
        if (e.Owner is { Length: > 0 } owner)
            line.Append(owner).Append(": ");
        line.Append(Short(e.Text, MostItem));
        if (e.From is { } from)
            line.Append(" (from ").Append(Short(from.Title, 40)).Append(", ").Append(from.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).Append(')');
        return line.ToString();
    }

    /// <summary>Something waiting on you: its reference (or title), why it's yours, and its card's facts once read.</summary>
    private static string Waiting(PreparedItem p)
    {
        var line = new StringBuilder(p.Item.Ref?.ToString() ?? Short(p.Item.Title, MostItem));
        line.Append(" (").Append(Short(p.Item.Why, MostItem / 2)).Append(')');
        if (p.Card is { Found: true } card)
            Facts(line, card);
        else if (p.Item.Ref is not null)
            line.Append(": ").Append(Short(p.Item.Title, MostItem));
        return line.ToString();
    }

    /// <summary>A reference and the facts its sources give: kind, state and title, then each source's details.</summary>
    private static string Reference(AgendaEntry e, string? project)
    {
        var line = new StringBuilder(e.Text);
        if (e.Card is not { Found: true } card)
            return line.Append(e.Status switch { AgendaKinds.Missing => " (no source knows it)", AgendaKinds.Local => " (not looked up)", _ => "" }).Append(Past(e, project)).ToString();
        Facts(line, card);
        return line.Append(Past(e, project)).ToString();
    }

    private static void Facts(StringBuilder line, ContextCard card)
    {
        var head = new[] { card.Kind is "pullRequest" ? "pull request" : card.Kind, card.State }.Where(s => !string.IsNullOrWhiteSpace(s));
        line.Append(" (").AppendJoin(", ", head).Append(')');
        if (!string.IsNullOrWhiteSpace(card.Title))
            line.Append(": ").Append(Short(card.Title, MostItem));
        foreach (var facet in card.Facets.Where(f => f.Problem is null))
        {
            var details = facet.Notes.Take(MostNotes).Select(n => $"{n.Label}: {Short(n.Text, MostItem / 2)}").ToList();
            if (facet.Question is { } question)
                details.Add($"waits on: {Short(question.Text, MostItem / 2)}");
            if (details.Count > 0)
                line.Append(". ").Append(facet.SourceName).Append(": ").AppendJoin("; ", details);
        }
    }

    /// <summary>The last earlier meeting of the recording's own project that named it, and what it said there.</summary>
    private static string Past(AgendaEntry e, string? project)
    {
        if (project is null || e.Past.FirstOrDefault(p => string.Equals(p.ProjectKey, project, StringComparison.Ordinal)) is not { } last)
            return "";
        var said = last.Decisions.Select(d => "decided " + Short(d, MostItem / 2))
            .Concat(last.Actions.Select(a => $"{a.Owner} took {Short(a.Task, MostItem / 2)}{(a.Done ? " (done)" : "")}"));
        return $". Last discussed {last.From.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}{(said.Any() ? ": " + string.Join("; ", said) : "")}";
    }

    private static string Stamp(double at) => string.Create(CultureInfo.InvariantCulture, $"[{(int)at / 60}:{(int)at % 60:00}]");

    private static string Short(string text, int most)
    {
        var flat = text.ReplaceLineEndings(" ").Trim();
        return flat.Length > most ? flat[..(most - 1)] + "…" : flat;
    }
}
