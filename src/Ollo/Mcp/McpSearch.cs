using System.Globalization;
using System.Text.Json.Nodes;
using Ollo.Catalog;
using Ollo.Index;
using Ollo.Machines;
using Ollo.Trains.Ask;

namespace Ollo.Mcp;

/// <summary>
/// <c>search_meetings</c>: the meetings that match a search, best first, scored the way Ask picks meetings. Words count
/// three times in the notes (title, gist, summary, decisions, action items, questions, your notes) and once per
/// transcript line; with an embedding model, the closest stretch of transcript in the meeting's index counts most.
/// Only what you kept is searched: dismissed items and discarded meetings never match. The issues and pull requests a
/// meeting named are searched with its notes, and a search that is one (<c>owner/repo#238</c>, <c>repo#238</c>) puts the
/// meetings that named it first.
/// </summary>
public sealed class McpSearch(McpLibrary library)
{
    private const int MostExcerpts = 4;
    private const int ExcerptChars = 240;
    private const double Near = 0.3;

    /// <summary>What each mention of the issue or pull request searched for adds: more than any count of words.</summary>
    private const double Named = 50;

    private const string NamedHere = "issue or pull request named";

    private sealed record Piece(string Where, string Text, double? At = null, string? Speaker = null);

    private sealed record Match(TimelineMeeting Meeting, string? Gist, double Score, IReadOnlyList<Piece> Excerpts);

    public async Task<JsonObject> Run(McpArgs args, CancellationToken ct)
    {
        var query = args.Required("query", 300);
        var limit = args.Number("limit", 10, 1, 25);
        var offset = args.Number("offset", 0, 0, 10_000);
        var shelf = await library.Shelf(ct).ConfigureAwait(false);
        var project = args.Text("project", 200) is { } p ? shelf.Project(p).Key : null;
        // Short words ("Q3") aren't search words for Ask; then the whole search is the one thing to find.
        var words = QuestionWords.Of(query) is { Count: > 0 } w ? w : [query];
        var vector = await library.Query(query, ct).ConfigureAwait(false);
        var named = McpRefQuery.Named(query);

        var matches = new List<Match>();
        foreach (var m in shelf.Meetings.Where(m => project is null || string.Equals(m.ProjectKey, project, StringComparison.Ordinal)))
            if (await Score(shelf, m, query, words, named, vector, ct).ConfigureAwait(false) is { } match)
                matches.Add(match);
        // Meetings are newest first, and the sort is stable: equal scores keep the newest first.
        var ranked = matches.OrderByDescending(x => x.Score).ToList();
        var page = ranked.Skip(offset).Take(limit).ToList();
        var answer = new JsonObject
        {
            ["query"] = query,
            ["total"] = ranked.Count,
            ["meetings"] = McpJson.Array(page.Select(x => Hit(shelf, x, query, words))),
        };
        if (offset + page.Count < ranked.Count)
            answer["next_offset"] = offset + page.Count;
        if (ranked.Count == 0)
            answer["note"] = "No meeting matches. Try other words, or recent_meetings.";
        return answer;
    }

    private async Task<Match?> Score(McpShelf shelf, TimelineMeeting m, string query, IReadOnlyList<string> words, McpRefQuery? named, float[]? vector, CancellationToken ct)
    {
        var read = await library.Read(shelf, m, ct).ConfigureAwait(false);
        var notes = Notes(read).ToList();
        var lines = (await library.Transcript(shelf, m, ct).ConfigureAwait(false))
            .Select(l => new Piece("transcript", l.Text, l.Start, SpeakerName.For(m.SpeakerNames, l.Speaker)))
            .ToList();
        double score = words.Sum(w => 3 * notes.Sum(n => Count(n.Text, w)) + lines.Count(l => Has(l.Text, w)));
        if (named is not null)
            score += Named * read.References.Where(r => named.Matches(r.Ref)).Sum(r => r.Mentions.Count);
        // A search for an issue or pull request shows where it was named first.
        var excerpts = notes.Where(n => Matches(n.Text, query, words))
            .OrderBy(n => named is not null && string.Equals(n.Where, NamedHere, StringComparison.Ordinal) ? 0 : 1)
            .ToList();
        if (vector is not null && await library.Index(m, ct).ConfigureAwait(false) is { } index)
        {
            // Only the transcript's stretches: the index also holds the decisions and action items as they were
            // summarized, dismissed ones included, and those must not make a meeting match.
            var near = index.Nearest(vector, MeetingIndex.Turns, Near, take: 2).ToList();
            score = near.Count > 0 ? near[0].Score * 100 + score : score;
            excerpts.AddRange(near.Select(n => new Piece("transcript, by meaning", shelf.Corrector.Fix(n.Item.Text), n.Item.At)));
        }
        if (score <= 0)
            return null;
        excerpts.AddRange(lines.Where(l => Matches(l.Text, query, words)));
        return new Match(m, read.Notes?.Gist, score, excerpts.Take(MostExcerpts).ToList());
    }

    /// <summary>What you kept of the notes: dismissed items are already gone from them.</summary>
    private static IEnumerable<Piece> Notes(McpMeeting read)
    {
        var m = read.Meeting;
        yield return new Piece("title", McpJson.Title(m));
        if (read.Notes is { } n)
        {
            yield return new Piece("summary", $"{n.Gist} {n.Summary}");
            foreach (var d in n.Decisions)
                yield return new Piece("decision", d);
            foreach (var q in n.Questions)
                yield return new Piece("open question", q);
        }
        foreach (var a in read.Actions)
            yield return new Piece("action item", $"{a.Owner}: {a.Task}");
        if (!string.IsNullOrWhiteSpace(m.Notes))
            yield return new Piece("the user's notes", m.Notes);
        foreach (var mark in m.Marks)
            yield return new Piece("the user's note", mark.Text, mark.At);
        foreach (var r in read.References)
            foreach (var x in r.Mentions)
            {
                var said = x.Lines.FirstOrDefault(l => l.StartsWith(string.Create(CultureInfo.InvariantCulture, $"#{x.Turn} "), StringComparison.Ordinal)) ?? x.Said;
                yield return new Piece(NamedHere, $"{r.Ref}: {said}", x.At);
            }
    }

    private static JsonObject Hit(McpShelf shelf, Match x, string query, IReadOnlyList<string> words)
    {
        var hit = McpJson.Head(shelf, x.Meeting);
        hit["gist"] = x.Gist;
        hit["excerpts"] = McpJson.Array(x.Excerpts.Select(e =>
        {
            var excerpt = new JsonObject { ["where"] = e.Where, ["text"] = McpJson.Clip(e.Text, ExcerptChars, Position(e.Text, query, words)) };
            if (e.At is { } seconds)
                excerpt["at"] = McpJson.Stamp(seconds);
            if (e.Speaker is { } speaker)
                excerpt["speaker"] = speaker;
            return excerpt;
        }));
        return hit;
    }

    /// <summary>Where the search (or else its first word) is in the text; 0 when neither is.</summary>
    private static int Position(string text, string query, IReadOnlyList<string> words)
    {
        var flat = string.Join(' ', text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)).Trim();
        return new[] { query }.Concat(words).Select(w => flat.IndexOf(w, StringComparison.OrdinalIgnoreCase)).FirstOrDefault(i => i >= 0, 0);
    }

    private static bool Matches(string text, string query, IReadOnlyList<string> words) => Has(text, query) || words.Any(w => Has(text, w));

    private static bool Has(string text, string word) => text.Contains(word, StringComparison.OrdinalIgnoreCase);

    private static int Count(string text, string word)
    {
        var n = 0;
        for (var i = text.IndexOf(word, StringComparison.OrdinalIgnoreCase); i >= 0; i = text.IndexOf(word, i + word.Length, StringComparison.OrdinalIgnoreCase))
            n++;
        return n;
    }
}
