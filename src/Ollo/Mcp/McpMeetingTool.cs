using System.Text.Json.Nodes;
using Ollo.Machines;

namespace Ollo.Mcp;

/// <summary>
/// <c>get_meeting</c>: one meeting's notes as you kept them, and, when asked, a page of its transcript with your
/// speaker names and correction rules applied.
/// </summary>
public sealed class McpMeetingTool(McpLibrary library)
{
    /// <summary>A transcript page stops here even before its line count, so one answer stays readable.</summary>
    private const int PageChars = 60_000;

    public async Task<JsonObject> Run(McpArgs args, CancellationToken ct)
    {
        var id = args.Required("id", 64);
        var withTranscript = args.Flag("include_transcript", fallback: false);
        var offset = args.Number("transcript_offset", 0, 0, 1_000_000);
        var limit = args.Number("transcript_limit", 300, 1, 1000);
        var shelf = await library.Shelf(ct).ConfigureAwait(false);
        var m = shelf.Meeting(id);
        var read = await library.Read(shelf, m, ct).ConfigureAwait(false);

        var answer = McpJson.Head(shelf, m);
        answer["state"] = m.State;
        if (m.AudioSeconds is { } seconds)
            answer["minutes"] = Math.Round(seconds / 60, 1, MidpointRounding.AwayFromZero);
        answer["tags"] = McpJson.Strings(m.Tags);
        answer["speakers"] = McpJson.Strings(m.SpeakerNames.Where(s => s.Name.Length > 0).Select(s => s.Name));
        Notes(answer, read);
        answer["my_notes"] = string.IsNullOrWhiteSpace(m.Notes) ? null : m.Notes.Trim();
        answer["my_notes_at_moments"] = McpJson.Array(m.Marks.Select(k => new JsonObject { ["at"] = McpJson.Stamp(k.At), ["text"] = k.Text }));
        if (withTranscript)
            answer["transcript"] = await Transcript(shelf, m, offset, limit, ct).ConfigureAwait(false);
        return answer;
    }

    private static void Notes(JsonObject answer, McpMeeting read)
    {
        if (read.Notes is not { } n)
        {
            answer["note"] = $"Not summarized yet (the meeting is {read.Meeting.State}): there are no notes.";
            return;
        }
        answer["gist"] = n.Gist;
        answer["summary"] = n.Summary;
        // The meeting type's sections (Standup's Blockers, say): the model's summary, not checked like decisions.
        if (n.Sections is { Count: > 0 } sections)
        {
            answer["meeting_type"] = n.TypeName;
            answer["sections"] = McpJson.Array(sections.Select(s => new JsonObject { ["name"] = s.Name, ["items"] = McpJson.Strings(s.Items) }));
        }
        answer["decisions"] = McpJson.Array(n.Decisions.Select((d, i) => Item(d, n.EvidenceOfDecision(i)?.Maybe == true)));
        answer["action_items"] = McpJson.Array(read.Actions.Select(a =>
        {
            var item = Item(a.Task, a.Maybe);
            item["owner"] = a.Owner;
            item["done"] = a.Done;
            return item;
        }));
        answer["open_questions"] = McpJson.Strings(n.Questions);
    }

    /// <summary>An item; "maybe" when the transcript doesn't clearly back it up (the page lists those apart).</summary>
    private static JsonObject Item(string text, bool maybe)
    {
        var item = new JsonObject { ["text"] = text };
        if (maybe)
            item["maybe"] = true;
        return item;
    }

    private async Task<JsonObject> Transcript(McpShelf shelf, Catalog.TimelineMeeting m, int offset, int limit, CancellationToken ct)
    {
        var lines = await library.Transcript(shelf, m, ct).ConfigureAwait(false);
        var page = new JsonArray();
        var chars = 0;
        var i = offset;
        for (; i < lines.Count && page.Count < limit && (page.Count == 0 || chars < PageChars); i++)
        {
            var l = lines[i];
            var speaker = SpeakerName.For(m.SpeakerNames, l.Speaker);
            chars += l.Text.Length + speaker.Length;
            page.Add(new JsonObject { ["at"] = McpJson.Stamp(l.Start), ["speaker"] = speaker, ["text"] = l.Text });
        }
        var transcript = new JsonObject { ["total_lines"] = lines.Count, ["offset"] = offset, ["lines"] = page };
        if (i < lines.Count)
            transcript["next_offset"] = i;
        if (lines.Count == 0)
            transcript["note"] = "No transcript yet.";
        return transcript;
    }
}
