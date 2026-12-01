using System.Collections.Concurrent;
using Ollo.Summaries;

namespace Ollo.Trains.Summarize;

/// <summary>
/// The topic tags a summary file suggests, read once per version of the file: the health train asks about every
/// summarized meeting every 30 s, and a summary only changes when the meeting is summarized again (or imported).
/// </summary>
/// <remarks>Kept in memory, keyed by the file's path and checked against its size and when it was written.</remarks>
public static class SummaryTags
{
    private static readonly ConcurrentDictionary<string, (long Ticks, long Length, bool Found, IReadOnlyList<string>? Tags)> Known = new(StringComparer.Ordinal);

    /// <summary>
    /// Whether there is a summary that parses, and its tags: null for a summary made before summaries had tags.
    /// </summary>
    public static async Task<(bool Found, IReadOnlyList<string>? Tags)> Read(string path, CancellationToken ct)
    {
        var file = new FileInfo(path);
        if (!file.Exists)
            return (false, null);
        var ticks = file.LastWriteTimeUtc.Ticks;
        if (Known.TryGetValue(path, out var known) && known.Ticks == ticks && known.Length == file.Length)
            return (known.Found, known.Tags);
        var summary = await Stored.Read(path, ct).ConfigureAwait(false);
        var tags = summary?.Notes.Tags;
        Known[path] = (ticks, file.Length, summary is not null, tags);
        return (summary is not null, tags);
    }
}
