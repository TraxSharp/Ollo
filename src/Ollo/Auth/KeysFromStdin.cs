namespace Ollo.Auth;

/// <summary>
/// The keys the Mac app hands its child host over stdin (Ollo:KeysFromStdin): one <c>Sync=&lt;key&gt;</c> or
/// <c>User=&lt;key&gt;</c> per line, <c>Cloud=&lt;key&gt;</c> for the opt-in cloud model's API key and
/// <c>GitHub=&lt;token&gt;</c> and <c>Jira=&lt;token&gt;</c> for the GitHub and Jira context sources (Context/ContextOptions.cs), ended by a blank
/// line or the end of input. Other names are ignored, so nothing but those keys can be set this way.
/// </summary>
public static class KeysFromStdin
{
    private static readonly Dictionary<string, string> Names = new(StringComparer.Ordinal)
    {
        ["Sync"] = "Ollo:Keys:Sync",
        ["User"] = "Ollo:Keys:User",
        ["Cloud"] = "Ollo:Cloud:ApiKey",
        ["GitHub"] = "Ollo:Context:GitHub:Token",
        ["Jira"] = "Ollo:Context:Jira:Token",
    };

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
            if (Names.TryGetValue(name, out var setting) && value.Length > 0)
                keys[setting] = value;
        }
        return keys;
    }
}
