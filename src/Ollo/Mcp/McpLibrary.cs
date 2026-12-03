using System.Text.Json;
using Ollo.Audio;
using Ollo.Catalog;
using Ollo.Index;
using Ollo.Machines;
using Ollo.Summaries;
using Ollo.Trains.Transcribe;

namespace Ollo.Mcp;

/// <summary>
/// Reads meetings for the MCP tools, the way the page reads them: discarded meetings are left out, the correction rules
/// apply, and the items you dismissed in Review are taken out of the notes. Read-only: it moves no machine.
/// </summary>
public sealed class McpLibrary(MeetingCatalog catalog, MeetingPaths paths, MeetingIndexer indexer, TimeProvider clock)
{
    /// <summary>How long a search waits for the embedding model to turn its words into a vector, before going by words alone.</summary>
    private static readonly TimeSpan QueryTimeout = TimeSpan.FromSeconds(10);

    public async Task<McpShelf> Shelf(CancellationToken ct)
    {
        var view = await catalog.Timeline(ct).ConfigureAwait(false);
        var corrector = await catalog.Corrector(ct).ConfigureAwait(false);
        var meetings = view.Meetings.Where(m => !string.Equals(m.State, nameof(MeetingState.Discarded), StringComparison.Ordinal)).ToList();
        return new McpShelf(meetings, view.Projects, corrector);
    }

    /// <summary>The meeting's notes, corrected and without what you dismissed, with each action item's owner and done state.</summary>
    public async Task<McpMeeting> Read(McpShelf shelf, TimelineMeeting m, CancellationToken ct)
    {
        if (await Stored.Read(paths.Summary(m.Sha256), ct).ConfigureAwait(false) is not { } raw)
            return new McpMeeting(m, Notes: null, [], []);
        var done = new HashSet<string>(m.Done, StringComparer.OrdinalIgnoreCase);
        // Ticked by the text as shown, which is the corrected text, or the original if ticked before the rule (as ReadNotes).
        var rawTasks = raw.Notes.ActionItems.Select(a => a.Task.Trim()).ToList();
        var all = shelf.Corrector.Fix(raw)?.Notes ?? raw.Notes;
        var notes = Reviewing.WithoutDismissed(all, m.Reviewed);
        var actions = notes.ActionItems
            .Select(a =>
            {
                var i = all.ActionItems.ToList().IndexOf(a);
                var original = i >= 0 && i < rawTasks.Count ? rawTasks[i] : a.Task.Trim();
                var mine = string.Equals(a.Owner, "You", StringComparison.Ordinal);
                return new McpAction(
                    mine ? "You" : SpeakerName.For(m.SpeakerNames, a.Owner),
                    a.Task,
                    mine,
                    done.Contains(a.Task.Trim()) || done.Contains(original),
                    a.Evidence?.Maybe == true
                );
            })
            .ToList();
        var references = (raw.References ?? [])
            .Select(r => r with { Mentions = r.Mentions.Select(x => x with { Lines = x.Lines.Select(l => shelf.Corrector.Fix(l)).ToList() }).ToList() })
            .ToList();
        return new McpMeeting(m, notes, actions, references);
    }

    /// <summary>The transcript, corrected; empty before it is written.</summary>
    public async Task<IReadOnlyList<TranscriptLine>> Transcript(McpShelf shelf, TimelineMeeting m, CancellationToken ct) =>
        shelf.Corrector.Fix(await StoredTranscript.Read(paths.TranscriptJson(m.Sha256), ct).ConfigureAwait(false));

    /// <summary>The meeting's search index, or null without an embedding model or before it is built.</summary>
    public Task<MeetingIndex?> Index(TimelineMeeting m, CancellationToken ct) => MeetingIndex.Read(paths.Index(m.Sha256), indexer.Model, ct);

    /// <summary>
    /// The search as a vector, from the embedding model on your model server (as Ask does), or null without one, or
    /// when it fails or is slow: then search goes by words alone.
    /// </summary>
    public async Task<float[]?> Query(string query, CancellationToken ct)
    {
        if (indexer.Model is null)
            return null;
        using var timeout = new CancellationTokenSource(QueryTimeout, clock);
        using var both = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);
        try
        {
            return (await indexer.Queries([Queries.ForMeetings(query)], both.Token).ConfigureAwait(false))?[0];
        }
        catch (Exception e) when (!ct.IsCancellationRequested && e is HttpRequestException or InvalidDataException or JsonException or OperationCanceledException)
        {
            return null;
        }
    }
}
