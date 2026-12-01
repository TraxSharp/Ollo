using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ollo.Catalog;

namespace Ollo.Trains.Notes.Junctions;

/// <summary>
/// What each meeting's note was last written from, so the export renders again only a note whose inputs changed. A
/// note is written from the meeting and its entry, the project's name, the summary and transcript files, the
/// corrections and the time zone; the fingerprint is all of them, the files by their size and when they were written.
/// </summary>
/// <remarks>
/// Kept in memory, keyed by the note's path: the first export after a start renders every note once, as before.
/// It is only a shortcut: a note is skipped only when its fingerprint and the hash its Note machine holds are both
/// the ones recorded here.
/// </remarks>
internal static class NoteFingerprints
{
    private static readonly ConcurrentDictionary<string, (string Fingerprint, string Hash)> Last = new(StringComparer.Ordinal);

    public static string Of(TimelineMeeting meeting, string? projectName, string fileName, string summaryPath, string transcriptPath, string corrections, string zone)
    {
        var text = string.Join(
            '\n',
            JsonSerializer.Serialize(meeting),
            projectName ?? "",
            fileName,
            Stamp(summaryPath),
            Stamp(transcriptPath),
            corrections,
            zone
        );
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    /// <summary>True when the note at <paramref name="path"/> was last written from these inputs, giving <paramref name="hash"/>.</summary>
    public static bool Unchanged(string path, string fingerprint, string? hash) =>
        hash is not null && Last.TryGetValue(path, out var last) && string.Equals(last.Fingerprint, fingerprint, StringComparison.Ordinal) && string.Equals(last.Hash, hash, StringComparison.Ordinal);

    public static void Record(string path, string fingerprint, string hash) => Last[path] = (fingerprint, hash);

    private static string Stamp(string path)
    {
        var file = new FileInfo(path);
        return file.Exists ? $"{file.LastWriteTimeUtc.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture)}:{file.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)}" : "-";
    }
}
