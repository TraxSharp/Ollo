using Ollo.Audio;
using Ollo.Summaries;

namespace Ollo.Index;

/// <summary>
/// Builds a meeting's search index: its transcript in stretches of a few turns, and each decision and action item, as
/// vectors from the embedding model. Used by the Summarize train and, for meetings summarized before search, by the
/// health train.
/// </summary>
public sealed class MeetingIndexer(ModelClient model, MeetingPaths paths)
{
    private const int StretchChars = 700;
    private const int Batch = 32;

    /// <summary>The embedding model indexes are made with: the local one, else the cloud provider's (ModelClient.EmbeddingModel).</summary>
    public string? Model => model.EmbeddingModel;

    /// <summary>
    /// Whether this scope may make vectors now: not for a Keep-local meeting when the only embedding model is the
    /// cloud's (it is then found by its words).
    /// </summary>
    public bool CanIndex => Model is not null && model.CanEmbed;

    /// <summary>The index, written to <c>index/&lt;sha256&gt;.json</c>; null without an embedding model.</summary>
    public async Task<MeetingIndex?> Build(string sha256, IReadOnlyList<Turn> turns, MeetingNotes? notes, CancellationToken ct)
    {
        if (Model is not { } name || !model.CanEmbed)
            return null;
        var pieces = Stretches(turns).ToList();
        if (notes is not null)
        {
            pieces.AddRange(notes.Decisions.Select((d, i) => (MeetingIndex.Decision, d, notes.EvidenceOfDecision(i)?.At)));
            pieces.AddRange(notes.ActionItems.Select(a => (MeetingIndex.Action, $"{a.Owner}: {a.Task}", a.Evidence?.At)));
        }
        var items = new List<IndexItem>(pieces.Count);
        foreach (var chunk in pieces.Chunk(Batch))
        {
            var vectors = await model.Embed(chunk.Select(p => p.Item2).ToList(), ct).ConfigureAwait(false) ?? [];
            items.AddRange(chunk.Zip(vectors, (p, v) => new IndexItem { Kind = p.Item1, Text = p.Item2, At = p.Item3, Vector = v }));
        }
        var index = new MeetingIndex { Model = name, Items = items };
        await index.Write(paths.Index(sha256), ct).ConfigureAwait(false);
        return index;
    }

    /// <summary>Vectors for search queries (each with its instruction), or null without an embedding model.</summary>
    public Task<float[][]?> Queries(IReadOnlyList<string> queries, CancellationToken ct) =>
        !CanIndex || queries.Count == 0 ? Task.FromResult<float[][]?>(null) : model.Embed(queries, ct);

    private static IEnumerable<(string, string, double?)> Stretches(IReadOnlyList<Turn> turns)
    {
        var lines = new List<string>();
        double? start = null;
        foreach (var turn in turns)
        {
            start ??= turn.Start;
            lines.Add(turn.Line);
            if (lines.Sum(l => l.Length) < StretchChars)
                continue;
            yield return (MeetingIndex.Turns, string.Join('\n', lines), start);
            lines.Clear();
            start = null;
        }
        if (lines.Count > 0)
            yield return (MeetingIndex.Turns, string.Join('\n', lines), start);
    }
}
