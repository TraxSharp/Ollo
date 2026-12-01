namespace Ollo.Catalog;

/// <summary>
/// Writes a meeting's file whole or not at all: to a temporary file beside it, then moved over it. A restart in the
/// middle leaves the old file (or none), never half of the new one for every reader to trip on.
/// </summary>
public static class AtomicFile
{
    public static async Task WriteAllTextAsync(string path, string text, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
        var temp = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            await File.WriteAllTextAsync(temp, text, ct).ConfigureAwait(false);
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            File.Delete(temp);
        }
    }
}
