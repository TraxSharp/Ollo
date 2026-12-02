using System.Globalization;
using System.Text;
using Ollo.Catalog;
using Ollo.Machines;
using Ollo.Summaries;
using Ollo.Trains.Transcribe;

namespace Ollo.Trains.Ask;

/// <summary>One meeting as the model reads it for a question: its notes, and the transcript lines that matter.</summary>
internal static class MeetingExcerpt
{
    private const int MaxLines = 14;

    /// <summary>How well a meeting matches the question's words: notes count more than transcript lines.</summary>
    public static int Score(TimelineMeeting m, MeetingSummary? summary, IReadOnlyList<TranscriptLine> lines, IReadOnlyList<string> words)
    {
        if (words.Count == 0)
            return 0;
        var notes = Notes(m, summary);
        return words.Sum(w => 3 * Count(notes, w) + lines.Count(l => l.Text.Contains(w, StringComparison.OrdinalIgnoreCase)));
    }

    public static string Write(int n, TimelineMeeting m, MeetingSummary? summary, IReadOnlyList<TranscriptLine> lines, IReadOnlyList<string> words, IReadOnlyList<string> passages)
    {
        var sb = new StringBuilder();
        var at = (m.RecordedAt ?? m.AnnouncedAt).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        sb.Append(CultureInfo.InvariantCulture, $"[{n}] {m.Title ?? Path.GetFileNameWithoutExtension(m.FileName)} ({at})\n");
        sb.Append(Notes(m, summary));
        foreach (var passage in passages)
            sb.Append("Passage closest to the question:\n").Append(passage).Append('\n');
        var matching = lines.Where(l => words.Any(w => l.Text.Contains(w, StringComparison.OrdinalIgnoreCase))).Take(passages.Count > 0 ? MaxLines / 2 : MaxLines).ToList();
        if (matching.Count > 0)
        {
            sb.Append("Transcript excerpts:\n");
            foreach (var l in matching)
            {
                var t = TimeSpan.FromSeconds(Math.Floor(l.Start));
                sb.Append(CultureInfo.InvariantCulture, $"[{(int)t.TotalMinutes}:{t.Seconds:00}] {SpeakerName.For(m.SpeakerNames, l.Speaker)}: {l.Text}\n");
            }
        }
        return sb.Append('\n').ToString();
    }

    private static string Notes(TimelineMeeting m, MeetingSummary? summary)
    {
        var sb = new StringBuilder();
        if (summary?.Notes is { } n)
        {
            sb.Append("Gist: ").Append(n.Gist).Append('\n');
            sb.Append("Summary: ").Append(n.Summary).Append('\n');
            foreach (var section in n.Sections ?? [])
                sb.Append(section.Name).Append(": ").AppendJoin("; ", section.Items).Append('\n');
            foreach (var d in n.Decisions)
                sb.Append("Decision: ").Append(d).Append('\n');
            foreach (var a in n.ActionItems)
                sb.Append("Action item: ").Append(SpeakerName.For(m.SpeakerNames, a.Owner)).Append(": ").Append(a.Task).Append('\n');
        }
        if (!string.IsNullOrWhiteSpace(m.Notes))
            sb.Append("The user's notes: ").Append(m.Notes.Trim()).Append('\n');
        foreach (var mark in m.Marks)
        {
            sb.Append(CultureInfo.InvariantCulture, $"The user's note at {mark.Stamp()}: {mark.Text.Replace('\n', ' ')}\n");
        }
        return sb.ToString();
    }

    private static int Count(string text, string word)
    {
        var n = 0;
        for (var i = text.IndexOf(word, StringComparison.OrdinalIgnoreCase); i >= 0; i = text.IndexOf(word, i + word.Length, StringComparison.OrdinalIgnoreCase))
            n++;
        return n;
    }
}
