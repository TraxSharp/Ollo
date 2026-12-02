using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Ollo.Audio;
using Ollo.Machines;
using Ollo.Summaries;
using Ollo.Trains.Transcribe;

namespace Ollo.Obsidian;

/// <summary>
/// Reads a whole meeting back from its Obsidian note, to bring a meeting this app doesn't have (one recorded by another
/// copy of Ollo, or from before a reinstall) back from the vault: what <see cref="NoteWriter"/> wrote, the other way.
/// The gist, summary, the meeting type's sections, decisions (with where they were made, and "maybe"), action items
/// (with owners and ticks), open questions, your notes and notes at moments, and the transcript, one line per turn.
/// Not the audio, which a note doesn't hold. Null for a note that isn't a meeting's (no <c>meeting</c> hash, or no transcript).
/// </summary>
public static partial class NoteImport
{
    private const string Summary = "## Summary";
    private const string Decisions = "## Decisions";
    private const string Questions = "## Open questions";
    internal const string TranscriptHeading = "## Transcript";

    /// <summary>The headings the app writes after the summary; a summary's own headings are anything else.</summary>
    private static readonly HashSet<string> AppHeadings = new(StringComparer.OrdinalIgnoreCase)
    {
        Decisions, NoteWriter.ActionsHeading, Questions, "## Since last time", "## Changes earlier decisions",
    };

    /// <summary>
    /// The meeting in the note; <paramref name="custom"/> are your own meeting types, to know the note's type by its
    /// name (a type this copy doesn't know keeps its sections, under its name, but no key).
    /// </summary>
    public static ImportedNote? Parse(string text, TimeZoneInfo zone, IReadOnlyList<MeetingType>? custom = null)
    {
        var (lines, properties, body) = NoteReader.Front(text);
        string? One(string key) => properties.TryGetValue(key, out var v) && v.Count > 0 && v[0].Length > 0 ? v[0] : null;
        if (One("meeting") is not { } sha || !MeetingPaths.IsSha256(sha))
            return null;
        var (myNotes, transcript) = NoteReader.Anchors(lines, body);
        if (transcript < 0)
            return null;
        var notesEnd = myNotes < 0 ? transcript : myNotes;

        var (turns, marks) = ReadTranscript(lines, transcript + 1);
        var minutes = int.TryParse(One("minutes"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var m) ? m : (int?)null;
        var seconds = minutes is { } min ? min * 60.0 : turns.Count > 0 ? turns[^1].End : (double?)null;
        var edit = NoteReader.Read(text, zone);
        return new ImportedNote
        {
            Sha256 = sha,
            Edit = edit,
            Notes = ReadNotes(lines, body, notesEnd, edit, Typed(One(NoteWriter.TypeProperty), custom ?? [])),
            Lines = Ended(turns, seconds),
            Marks = marks,
            AudioSeconds = seconds,
            Archived = string.Equals(One("status"), nameof(EntryState.Archived), StringComparison.OrdinalIgnoreCase),
        };
    }

    /// <summary>The note's meeting type: its name as the note has it, and its key when this copy knows it.</summary>
    private static (string Name, string? Key)? Typed(string? name, IReadOnlyList<MeetingType> custom)
    {
        var known = MeetingTypes.Named(name, custom);
        return name is null || known == MeetingTypes.General ? null : (name.Trim(), known?.Key);
    }

    /// <summary>The summary's notes, or null when the note has none (it was written before the summary).</summary>
    private static MeetingNotes? ReadNotes(string[] lines, int body, int end, NoteEdit edit, (string Name, string? Key)? type)
    {
        var summary = Array.FindIndex(lines, body, end - body, l => Is(l, Summary));
        var tail = TailStart(lines, summary < 0 ? body : summary + 1, end);
        // The type's sections sit between the summary and the app's headings, under a heading of the type's name.
        var block = type is { } t ? NoteReader.LastIndex(lines, summary < 0 ? body : summary + 1, tail, "## " + t.Name) : -1;
        var summaryEnd = block < 0 ? tail : block;
        var decisions = Bullets(lines, Section(lines, tail, end, Decisions)).Select(ReadDecision).ToList();
        var actions = Section(lines, tail, end, NoteWriter.ActionsHeading).Select(l => ActionLine.Match(lines[l])).Where(a => a.Success).Select(ReadAction).ToList();
        var questions = Bullets(lines, Section(lines, tail, end, Questions)).ToList();
        if (summary < 0 && block < 0 && decisions.Count == 0 && actions.Count == 0 && questions.Count == 0)
            return null;
        return new MeetingNotes
        {
            Title = edit.Title,
            Gist = Gist(lines, body, end),
            Summary = summary < 0 ? "" : string.Join('\n', lines[(summary + 1)..summaryEnd]).Trim(),
            Decisions = decisions.Select(d => d.Text).ToList(),
            DecisionEvidence = decisions.Select(d => d.Evidence).ToList(),
            ActionItems = actions,
            Questions = questions,
            // The note's own tags, so the health train doesn't summarize it again for want of tags.
            Tags = edit.Tags,
            Type = type?.Key,
            TypeName = type?.Name,
            Sections = type is null ? null : block < 0 ? [] : ReadSections(lines, block + 1, tail),
        };
    }

    /// <summary>Each <c>### Heading</c> in <c>[from, end)</c> with the bullets under it; one without bullets is left out.</summary>
    private static List<NoteSection> ReadSections(string[] lines, int from, int end)
    {
        var sections = new List<NoteSection>();
        for (var i = from; i < end; i++)
        {
            if (!lines[i].StartsWith("### ", StringComparison.Ordinal))
                continue;
            var name = lines[i][4..].Trim();
            var items = new List<string>();
            for (var j = i + 1; j < end && !lines[j].StartsWith('#'); j++)
                if (lines[j].StartsWith("- ", StringComparison.Ordinal) && lines[j][2..].Trim() is { Length: > 0 } item)
                    items.Add(item);
            if (name.Length > 0 && items.Count > 0)
                sections.Add(new NoteSection { Name = name, Items = items });
        }
        return sections;
    }

    /// <summary>
    /// Where the app's headings after the summary start: the run of them just before My notes. The app writes each
    /// once, so one seen again (the summary's own "Action items", say) is the summary's.
    /// </summary>
    private static int TailStart(string[] lines, int from, int end)
    {
        var tail = end;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = end - 1; i >= from; i--)
        {
            if (!lines[i].StartsWith("## ", StringComparison.Ordinal))
                continue;
            var heading = lines[i].TrimEnd();
            if (!AppHeadings.Contains(heading) || !seen.Add(heading))
                break;
            tail = i;
        }
        return tail;
    }

    /// <summary>The body's first quoted line before any heading: the gist.</summary>
    private static string Gist(string[] lines, int body, int end)
    {
        for (var i = body; i < end && !lines[i].StartsWith("## ", StringComparison.Ordinal); i++)
            if (lines[i].StartsWith("> ", StringComparison.Ordinal))
                return lines[i][2..].Trim();
        return "";
    }

    private static (string Text, Evidence? Evidence) ReadDecision(string line)
    {
        var d = DecisionLine.Match(line);
        var text = d.Groups["t"].Value.Trim();
        double? at = d.Groups["m"].Success ? Clock(d.Groups["m"].Value, d.Groups["s"].Value) : null;
        var maybe = d.Groups["maybe"].Success;
        return (text, at is null && !maybe ? null : new Evidence { At = at, Maybe = maybe });
    }

    private static ActionItem ReadAction(Match a)
    {
        var owner = a.Groups["o"].Value.Trim();
        var maybe = owner.EndsWith(" (maybe)", StringComparison.Ordinal);
        return new ActionItem
        {
            Owner = maybe ? owner[..^8].Trim() : owner,
            Task = a.Groups["t"].Value.Trim(),
            Evidence = maybe ? new Evidence { Maybe = true } : null,
        };
    }

    /// <summary>Each turn (<c>**Name** [m:ss] text</c>) and each callout (<c>&gt; [!note] m:ss</c>, then quoted lines).</summary>
    private static (List<TranscriptLine> Turns, List<Mark> Marks) ReadTranscript(string[] lines, int from)
    {
        var turns = new List<TranscriptLine>();
        var marks = new List<Mark>();
        for (var i = from; i < lines.Length; i++)
        {
            var line = lines[i];
            if (Callout.Match(line) is { Success: true } c)
            {
                var text = new StringBuilder();
                while (i + 1 < lines.Length && lines[i + 1].StartsWith('>'))
                    text.Append(text.Length > 0 ? "\n" : "").Append(lines[++i].TrimStart('>').TrimStart(' '));
                if (text.Length > 0)
                    marks.Add(new Mark { At = Clock(c.Groups["m"].Value, c.Groups["s"].Value), Text = text.ToString() });
            }
            else if (Turn.Match(line) is { Success: true } t)
            {
                turns.Add(new TranscriptLine(Clock(t.Groups["m"].Value, t.Groups["s"].Value), 0, t.Groups["n"].Value.Trim(), t.Groups["t"].Value.Trim()));
            }
            else if (line.Trim().Length > 0 && turns.Count > 0)
            {
                // A turn you broke onto several lines in Obsidian.
                turns[^1] = turns[^1] with { Text = (turns[^1].Text + " " + line.Trim()).Trim() };
            }
        }
        return (turns, marks);
    }

    /// <summary>Each turn ends where the next begins; the last at the end of the recording, or a few seconds on.</summary>
    private static List<TranscriptLine> Ended(List<TranscriptLine> turns, double? seconds) =>
        turns
            .Select((t, i) => t with { End = i + 1 < turns.Count ? Math.Max(t.Start, turns[i + 1].Start) : Math.Max(t.Start + 3, seconds ?? 0) })
            .ToList();

    private static IEnumerable<int> Section(string[] lines, int from, int end, string heading)
    {
        var start = Array.FindIndex(lines, from, Math.Max(0, end - from), l => Is(l, heading));
        if (start < 0)
            yield break;
        for (var i = start + 1; i < end && !lines[i].StartsWith("## ", StringComparison.Ordinal); i++)
            yield return i;
    }

    private static IEnumerable<string> Bullets(string[] lines, IEnumerable<int> section) =>
        section.Select(i => lines[i]).Where(l => l.StartsWith("- ", StringComparison.Ordinal)).Select(l => l[2..].Trim()).Where(l => l.Length > 0);

    private static bool Is(string line, string heading) => string.Equals(line.TrimEnd(), heading, StringComparison.OrdinalIgnoreCase);

    private static double Clock(string minutes, string seconds) =>
        int.Parse(minutes, CultureInfo.InvariantCulture) * 60 + int.Parse(seconds, CultureInfo.InvariantCulture);

    [GeneratedRegex(@"^(?<t>.*?)(?: \[(?<m>\d{1,5}):(?<s>\d\d)\])?(?<maybe> \*\(maybe\)\*)?$", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex DecisionLine { get; }

    [GeneratedRegex(@"^\s*-\s+\[[ xX]\]\s+\*\*(?<o>[^*]*)\*\*:\s*(?<t>.+)$", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ActionLine { get; }

    [GeneratedRegex(@"^\*\*(?<n>[^*]+)\*\* \[(?<m>\d{1,5}):(?<s>\d\d)\] ?(?<t>.*)$", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Turn { get; }

    [GeneratedRegex(@"^> \[!note\] (?<m>\d{1,5}):(?<s>\d\d)\s*$", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Callout { get; }
}
