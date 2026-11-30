using System.Text.Json;
using Ollo.Audio;
using Ollo.Catalog;
using Ollo.Summaries;
using Ollo.Trains.Transcribe;
using Trax.Core.Junction;

namespace Ollo.Trains.Library;

public class RunSearch(MeetingCatalog catalog, MeetingPaths paths) : Junction<SearchInput, SearchView>
{
    private const int Limit = 200;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = false,
        RespectRequiredConstructorParameters = false,
    };

    public override async Task<SearchView> Run(SearchInput input)
    {
        var text = input.Text.Trim();
        if (text.Length < 2)
            return new SearchView { Hits = [], More = false };
        var hits = new List<SearchHitView>();
        var view = await catalog.Timeline(CancellationToken).ConfigureAwait(false);
        var corrector = await catalog.Corrector(CancellationToken).ConfigureAwait(false);
        foreach (var m in view.Meetings.Where(m => !string.Equals(m.State, "Discarded", StringComparison.Ordinal)))
        {
            void Add(string where, string? value, double? start = null, string? speaker = null)
            {
                if (value is not null && value.Contains(text, StringComparison.OrdinalIgnoreCase))
                    hits.Add(new SearchHitView { Sha256 = m.Sha256, Where = where, Start = start, Speaker = speaker, Snippet = Snippet(value, text) });
            }
            Add("title", m.Title ?? m.FileName);
            Add("notes", m.Notes);
            foreach (var mark in m.Marks)
                Add("mark", mark.Text, mark.At);
            if (corrector.Fix(await Stored.Read(paths.Summary(m.Sha256), CancellationToken).ConfigureAwait(false)) is { } s)
            {
                Add("summary", s.Notes.Gist + " " + s.Notes.Summary);
                foreach (var d in s.Notes.Decisions)
                    Add("decision", d);
                foreach (var a in s.Notes.ActionItems)
                    Add("action", $"{a.Owner}: {a.Task}");
            }
            foreach (var line in corrector.Fix(await Lines(m.Sha256).ConfigureAwait(false)))
                Add("transcript", line.Text, line.Start, line.Speaker);
            if (hits.Count > Limit)
                break;
        }
        return new SearchView { Hits = hits.Take(Limit).ToList(), More = hits.Count > Limit };
    }

    private async Task<IReadOnlyList<TranscriptLine>> Lines(string sha)
    {
        var path = paths.TranscriptJson(sha);
        if (!File.Exists(path))
            return [];
        var stream = File.OpenRead(path);
        await using (stream.ConfigureAwait(false))
            return await JsonSerializer.DeserializeAsync<List<TranscriptLine>>(stream, Json, CancellationToken).ConfigureAwait(false) ?? [];
    }

    /// <summary>About 160 characters around the first match.</summary>
    private static string Snippet(string value, string text)
    {
        var flat = string.Join(' ', value.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries));
        var at = flat.IndexOf(text, StringComparison.OrdinalIgnoreCase);
        var from = Math.Max(0, at - 70);
        var to = Math.Min(flat.Length, at + text.Length + 90);
        return (from > 0 ? "…" : "") + flat[from..to] + (to < flat.Length ? "…" : "");
    }
}
