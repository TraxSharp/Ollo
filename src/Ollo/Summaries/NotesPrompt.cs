using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ollo.Trains.Transcribe;

namespace Ollo.Summaries;

/// <summary>What the model is told, and the shape its answer must have.</summary>
public static class NotesPrompt
{
    public const string System = """
        You write the notes for a meeting from its transcript. The transcript comes from automatic speech recognition,
        so expect misheard words: infer the intended meaning where it is clear, and never invent facts. Speakers are
        labelled "You" (the person who recorded the meeting and will read these notes) and "Speaker 1", "Speaker 2"
        and so on for everyone else, who may be called by name in the conversation. Write plainly, without filler.
        - gist: one sentence, at most 25 words: what the meeting was about and its main outcome.
        - summary: a few short paragraphs of Markdown (bullet lists where they help): what was discussed and concluded.
        - decisions: each decision actually made, one sentence each. Empty if none.
        - actionItems: each concrete follow-up someone agreed to or was asked to do. owner is the speaker label or a
          name used in the meeting ("You" for the recorder), or "Unassigned". Empty if none.
        - questions: questions left open. Empty if none.
        - tags: 3 to 5 topic tags for finding this meeting later: lowercase, one or two words joined by a hyphen
          (budget, hiring, q3-roadmap). Topics, never people's names. Reuse a tag from the list of existing tags when
          one fits.
        For a short or casual recording, keep everything brief.
        """;

    public static readonly JsonObject Schema = JsonNode.Parse("""
        {
          "type": "object",
          "properties": {
            "gist": { "type": "string" },
            "summary": { "type": "string" },
            "decisions": { "type": "array", "items": { "type": "string" } },
            "actionItems": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": { "owner": { "type": "string" }, "task": { "type": "string" } },
                "required": ["owner", "task"]
              }
            },
            "questions": { "type": "array", "items": { "type": "string" } },
            "tags": { "type": "array", "items": { "type": "string" } }
          },
          "required": ["gist", "summary", "decisions", "actionItems", "questions", "tags"]
        }
        """)?.AsObject() ?? throw new InvalidOperationException("The notes schema does not parse.");

    /// <summary>The transcript as the model reads it: one line per speaker turn, <c>[m:ss] Speaker: words</c>.</summary>
    public static IReadOnlyList<string> Turns(IReadOnlyList<TranscriptLine> lines)
    {
        var turns = new List<string>();
        var sb = new StringBuilder();
        string? speaker = null;
        foreach (var line in lines.Where(l => l.Text.Length > 0))
        {
            if (!string.Equals(line.Speaker, speaker, StringComparison.Ordinal))
            {
                if (sb.Length > 0)
                    turns.Add(sb.ToString());
                sb.Clear();
                var t = TimeSpan.FromSeconds(Math.Floor(line.Start));
                sb.Append(CultureInfo.InvariantCulture, $"[{(int)t.TotalMinutes}:{t.Seconds:00}] {line.Speaker}: {line.Text}");
                speaker = line.Speaker;
            }
            else
            {
                sb.Append(' ').Append(line.Text);
            }
        }
        if (sb.Length > 0)
            turns.Add(sb.ToString());
        return turns;
    }

    /// <summary>Turns packed into parts of at most <paramref name="maxChars"/> (a single longer turn is a part of its own).</summary>
    public static IReadOnlyList<string> Parts(IReadOnlyList<string> turns, int maxChars)
    {
        var parts = new List<string>();
        var sb = new StringBuilder();
        foreach (var turn in turns)
        {
            if (sb.Length > 0 && sb.Length + turn.Length + 1 > maxChars)
            {
                parts.Add(sb.ToString());
                sb.Clear();
            }
            sb.Append(turn).Append('\n');
        }
        if (sb.Length > 0)
            parts.Add(sb.ToString());
        return parts;
    }

    public static string ForPart(string about, string part, int index, int count) =>
        count == 1
            ? $"{about}\n\nTranscript:\n{part}"
            : string.Create(CultureInfo.InvariantCulture, $"{about}\n\nTranscript, part {index + 1} of {count}:\n{part}");

    public static string ForMerge(string about, IReadOnlyList<MeetingNotes> parts) =>
        $"{about}\n\nThese are the notes for consecutive parts of one meeting. Merge them into one set of notes for the whole meeting, without repeats:\n"
        + JsonSerializer.Serialize(parts, new JsonSerializerOptions(JsonSerializerDefaults.Web) { RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true });
}
