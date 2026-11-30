namespace Ollo.Auth;

/// <summary>
/// The keys the Mac app hands its child host over stdin (Ollo:KeysFromStdin): one <c>Sync=&lt;key&gt;</c> or
/// <c>User=&lt;key&gt;</c> per line, ended by a blank line or the end of input. Other names are ignored, so nothing but
/// the two keys can be set this way.
/// </summary>
public static class KeysFromStdin
{
    private static readonly string[] Names = ["Sync", "User"];

    /// <summary>Reads the host's own stdin. Opened as a file (macOS and Linux), since only input is read here.</summary>
    public static IReadOnlyDictionary<string, string?> ReadStdin()
    {
        using var stdin = new StreamReader("/dev/stdin");
        return Read(stdin);
    }

    public static IReadOnlyDictionary<string, string?> Read(TextReader input)
    {
        var keys = new Dictionary<string, string?>(StringComparer.Ordinal);
        for (var line = input.ReadLine(); !string.IsNullOrEmpty(line); line = input.ReadLine())
        {
            var eq = line.IndexOf('=', StringComparison.Ordinal);
            if (eq <= 0)
                continue;
            var name = line[..eq];
            var value = line[(eq + 1)..].Trim();
            if (Names.Contains(name, StringComparer.Ordinal) && value.Length > 0)
                keys[$"Ollo:Keys:{name}"] = value;
        }
        return keys;
    }
}
