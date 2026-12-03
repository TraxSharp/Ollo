using System.Text;

namespace Ollo.Context;

/// <summary>
/// The repositories a meeting may name, by how they sound: <c>WidgetShop</c>, <c>widget-shop</c> and "widget shop"
/// are all <c>widgetshop</c>. Spoken aliases (<see cref="ContextOptions.Aliases"/>) are added the same way. Where two
/// owners have a repository of the same name, the first source's first one wins (GitHub lists the most recently pushed
/// first); an alias or "owner/repo" said in full settles it otherwise.
/// </summary>
public sealed class RepositoryNames
{
    /// <summary>The most words one name may take ("the citizen action portal api").</summary>
    public const int MostWords = 5;

    /// <summary>Names shorter than this are left out: "ui", "db" and "app" are said too often to mean a repository.</summary>
    public const int ShortestName = 3;

    public static readonly RepositoryNames None = new([], "");

    private readonly Dictionary<string, KnownRepository> _byName = new(StringComparer.Ordinal);
    private readonly List<KnownRepository> _all = [];

    public RepositoryNames(IEnumerable<KnownRepository> repositories, string aliases)
    {
        foreach (var (alias, repo) in Aliases(aliases))
            _byName.TryAdd(alias, repo);
        _all.AddRange(repositories.DistinctBy(r => r.Repository, StringComparer.OrdinalIgnoreCase));
        foreach (var repo in _all)
        {
            var name = Key(repo.Repo);
            if (name.Length >= ShortestName && !Common.Contains(name))
                _byName.TryAdd(name, repo);
            // A repository can be named with its owner too: "acme widget shop".
            _byName.TryAdd(Key(repo.Owner) + name, repo);
        }
        // The names a source says people use for one come after its own and the aliases.
        foreach (var repo in _all)
            foreach (var spoken in repo.Spoken.Select(Key).Where(s => s.Length >= ShortestName && !Common.Contains(s)))
                _byName.TryAdd(spoken, repo);
    }

    public int Count => _byName.Count;

    /// <summary>Every repository the sources know, once each, in their order (GitHub's most recently pushed first).</summary>
    public IReadOnlyList<KnownRepository> All => _all;

    /// <summary>The longest name that starts at <paramref name="at"/>, and how many words it took.</summary>
    public (KnownRepository Repository, int Words)? Longest(IReadOnlyList<string> words, int at)
    {
        if (_byName.Count == 0)
            return null;
        var joined = new StringBuilder();
        (KnownRepository, int)? best = null;
        for (var n = 0; n < MostWords && at + n < words.Count; n++)
        {
            joined.Append(words[at + n]);
            if (_byName.TryGetValue(joined.ToString(), out var repo))
                best = (repo, n + 1);
        }
        return best;
    }

    /// <summary>How a name sounds: lower case letters and digits only.</summary>
    public static string Key(string name)
    {
        var key = new StringBuilder(name.Length);
        foreach (var c in name)
            if (char.IsLetterOrDigit(c))
                key.Append(char.ToLowerInvariant(c));
        return key.ToString();
    }

    /// <summary><c>spoken words=owner/repo</c>, separated by <c>;</c>; malformed ones are skipped.</summary>
    public static IEnumerable<(string Alias, KnownRepository Repo)> Aliases(string aliases)
    {
        foreach (var part in aliases.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var eq = part.IndexOf('=', StringComparison.Ordinal);
            if (eq <= 0)
                continue;
            var target = part[(eq + 1)..].Trim().Split('/', StringSplitOptions.TrimEntries);
            var alias = Key(part[..eq]);
            if (target.Length == 2 && target[0].Length > 0 && target[1].Length > 0 && alias.Length > 0)
                yield return (alias, new KnownRepository(target[0], target[1]));
        }
    }

    /// <summary>Words too common in a meeting to stand for a repository by themselves.</summary>
    private static readonly HashSet<string> Common = new(StringComparer.Ordinal)
    {
        "api", "app", "web", "www", "docs", "site", "server", "client", "core", "main", "test", "tests", "the", "and", "data", "infra",
        "tools", "scripts", "config", "issues", "github", "notes", "home", "blog", "demo", "mobile", "backend", "frontend", "service",
    };
}
