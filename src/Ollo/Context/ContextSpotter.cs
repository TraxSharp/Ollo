using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Ollo.Context;

/// <summary>
/// Finds the issues and pull requests a meeting names, as speech recognition writes them, without a model: "PR 238 in
/// WidgetShop", "widget shop pull request two thirty-eight", "issue number 12 on the Ollo repo", "#41". A reference
/// is a number after <c>PR</c>, <c>pull request</c>, <c>issue</c>, <c>ticket</c> or <c>#</c>, with a repository the
/// sources know (<see cref="RepositoryNames"/>) right before it or just after it; with none, the repository the meeting
/// last named (the focus), if any. A Jira issue is its project's key right before a number ("WID-238", "wid two
/// thirty eight"), no kind word needed.
/// </summary>
public static partial class ContextSpotter
{
    /// <summary>A reference found, with the words it was found in.</summary>
    public sealed record Spotted(ContextRef Ref, string Said);

    /// <summary>
    /// The references in <paramref name="text"/>, each once, in the order said, and the repository last named
    /// (<paramref name="focus"/> when none is), for the next lines.
    /// </summary>
    public static (IReadOnlyList<Spotted> Found, KnownRepository? Focus) Spot(string text, RepositoryNames names, KnownRepository? focus)
    {
        var items = Items(Words(text), names);
        var found = new List<Spotted>();
        for (var i = 0; i < items.Count; i++)
        {
            if (items[i].Repo is { } named)
            {
                focus = named;
                // A Jira issue is its project's key and a number, with nothing between: "WID-238", "wid two thirty eight".
                // The project's name needs a kind word, as a repository's does ("widgets ticket 238"): "payments three
                // new merchants" isn't an issue.
                if (named.Owner is ContextRef.JiraOwner && IsKey(items[i].Word, named.Repo) && i + 1 < items.Count && items[i + 1].Number is { } issue)
                {
                    var key = ContextRef.Jira(named.Repo, issue);
                    if (!found.Exists(f => string.Equals(f.Ref.Key, key.Key, StringComparison.Ordinal)))
                        found.Add(new Spotted(key, Around(items, i, i + 1)));
                    i++;
                }
                continue;
            }
            if (items[i].Number is not { } number || !IsReference(items, i, out var kindAt))
                continue;
            var repo = RepoBefore(items, kindAt) ?? RepoAfter(items, i) ?? focus;
            if (repo is null)
                continue;
            focus = repo;
            var target = new ContextRef(repo.Owner, repo.Repo, number);
            if (!found.Exists(f => string.Equals(f.Ref.Key, target.Key, StringComparison.Ordinal)))
                found.Add(new Spotted(target, Around(items, kindAt, i)));
        }
        return (found, focus);
    }

    // -- Words ------------------------------------------------------------------------------------------------------

    /// <summary>What a word is to the spotter: a repository, a number, <c>#</c>, a kind (<c>pr</c>, <c>issue</c>) or a plain word.</summary>
    private sealed record Item(string Word, int? Number = null, KnownRepository? Repo = null, bool Kind = false, bool Hash = false);

    [GeneratedRegex(@"#|\d+|[\p{L}\p{N}']+", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Token { get; }

    /// <summary>The words, lower case, with "'s" and apostrophes gone, and "PR238" split into "pr" and "238".</summary>
    internal static List<string> Words(string text)
    {
        var words = new List<string>();
        foreach (Match m in Token.Matches(text))
        {
            var w = m.Value.ToLowerInvariant();
            if (w.EndsWith("'s", StringComparison.Ordinal))
                w = w[..^2];
            w = w.Replace("'", "", StringComparison.Ordinal);
            if (w.Length == 0)
                continue;
            var letters = w.Length - w.TrimStart(Letters).Length;
            if (letters > 0 && letters < w.Length && w[letters..].All(char.IsAsciiDigit))
            {
                words.Add(w[..letters]);
                words.Add(w[letters..]);
            }
            else
                words.Add(w);
        }
        return words;
    }

    private static readonly char[] Letters = "abcdefghijklmnopqrstuvwxyz".ToCharArray();

    private static readonly HashSet<string> KindWords = new(StringComparer.Ordinal) { "pr", "prs", "issue", "issues", "ticket", "tickets", "bug", "mr" };

    private static List<Item> Items(List<string> words, RepositoryNames names)
    {
        var items = new List<Item>();
        for (var i = 0; i < words.Count;)
        {
            var w = words[i];
            if (names.Longest(words, i) is { } repo)
            {
                items.Add(new Item(string.Join(' ', words.Skip(i).Take(repo.Words)), Repo: repo.Repository));
                i += repo.Words;
                continue;
            }
            if (w is "p" && i + 1 < words.Count && words[i + 1] is "r")
            {
                items.Add(new Item("PR", Kind: true));
                i += 2;
                continue;
            }
            if (w is "pull" && i + 1 < words.Count && words[i + 1] is "request" or "requests")
            {
                items.Add(new Item("pull request", Kind: true));
                i += 2;
                continue;
            }
            if (KindWords.Contains(w))
            {
                items.Add(new Item(w, Kind: true));
                i++;
                continue;
            }
            if (w is "#")
            {
                items.Add(new Item(w, Hash: true));
                i++;
                continue;
            }
            if (w.All(char.IsAsciiDigit))
            {
                if (w.Length <= 7 && int.TryParse(w, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0)
                    items.Add(new Item(w, Number: n));
                else
                    items.Add(new Item(w));
                i++;
                continue;
            }
            if (SpokenNumbers.Read(words, i) is { } spoken)
            {
                items.Add(new Item(string.Join(' ', words.Skip(i).Take(spoken.Words)), Number: spoken.Value));
                i += spoken.Words;
                continue;
            }
            items.Add(new Item(w));
            i++;
        }
        return items;
    }

    /// <summary>
    /// Whether the number at <paramref name="at"/> is a reference: right after <c>#</c>, or a kind (<c>PR</c>,
    /// <c>issue</c>) with at most "number", "no" or <c>#</c> between them. <paramref name="kindAt"/> is where the kind is.
    /// </summary>
    /// <summary>Whether the words said are a Jira project's key itself ("wid", "w i d"), not its name.</summary>
    private static bool IsKey(string said, string key) =>
        string.Equals(said.Replace(" ", "", StringComparison.Ordinal), key, StringComparison.OrdinalIgnoreCase);

    private static bool IsReference(List<Item> items, int at, out int kindAt)
    {
        kindAt = at;
        for (var j = at - 1; j >= 0 && j >= at - 3; j--)
        {
            var item = items[j];
            if (item.Kind)
            {
                kindAt = j;
                return true;
            }
            if (item.Hash)
            {
                kindAt = j;
                if (j > 0 && items[j - 1].Kind)
                    kindAt = j - 1;
                return true;
            }
            if (item.Word is not ("number" or "no" or "num"))
                return false;
        }
        return false;
    }

    /// <summary>"WidgetShop PR 238", "widget shop's PR 238", "the WidgetShop repo's PR 238".</summary>
    private static KnownRepository? RepoBefore(List<Item> items, int kindAt)
    {
        for (var j = kindAt - 1; j >= 0 && j >= kindAt - 2; j--)
        {
            if (items[j].Repo is { } repo)
                return repo;
            if (items[j].Word is not ("repo" or "repository" or "the"))
                return null;
        }
        return null;
    }

    /// <summary>"PR 238 in WidgetShop", "issue 12 on the Ollo repo", "238 over in widget shop".</summary>
    private static KnownRepository? RepoAfter(List<Item> items, int numberAt)
    {
        for (var j = numberAt + 1; j < items.Count && j <= numberAt + 4; j++)
        {
            if (items[j].Repo is { } repo)
                return repo;
            if (items[j].Word is not ("in" or "on" or "for" or "from" or "of" or "over" or "the" or "at"))
                return null;
        }
        return null;
    }

    private static string Around(List<Item> items, int from, int to)
    {
        var start = Math.Max(0, from - 2);
        var end = Math.Min(items.Count - 1, to + 4);
        var said = new StringBuilder();
        for (var i = start; i <= end; i++)
            said.Append(i == start ? "" : " ").Append(items[i].Word);
        return said.ToString();
    }
}
