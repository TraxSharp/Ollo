using System.Globalization;
using System.Text.RegularExpressions;

namespace Ollo.Mcp;

/// <summary>
/// What <c>meetings_about</c> asks for: <c>owner/repo#238</c>, <c>owner/repo</c> (anything in it), <c>repo#238</c> or
/// <c>repo</c> (any owner's), or a GitHub link to a repository, an issue or a pull request. Names match in any case, as
/// GitHub's do.
/// </summary>
public sealed partial record McpRefQuery(string? Owner, string Repo, int? Number)
{
    [GeneratedRegex(@"^(?:https?://)?(?:www\.)?github\.com/(?<owner>[A-Za-z0-9-]+)/(?<repo>[A-Za-z0-9._-]+?)(?:\.git)?(?:/(?:issues|pull)/(?<number>\d{1,7}))?/?$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Link { get; }

    [GeneratedRegex(@"^(?:(?<owner>[A-Za-z0-9-]+)/)?(?<repo>[A-Za-z0-9._-]+)(?:\s*#\s*(?<number>\d{1,7}))?$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Typed { get; }

    /// <summary>The query in <paramref name="said"/> when it names an owner or a number (so is no plain word), else null.</summary>
    public static McpRefQuery? Named(string said)
    {
        var text = said.Trim();
        if (!Link.IsMatch(text) && !Typed.IsMatch(text))
            return null;
        var query = Parse(text);
        return query.Owner is null && query.Number is null ? null : query;
    }

    /// <summary>The query in <paramref name="said"/>; an argument error that says what it takes otherwise.</summary>
    public static McpRefQuery Parse(string said)
    {
        var text = said.Trim();
        var m = Link.Match(text);
        if (!m.Success)
            m = Typed.Match(text);
        if (!m.Success)
            throw new McpArgumentException("ref is owner/repo#number (an issue or pull request), owner/repo, or a GitHub link to one.");
        int? number = null;
        if (m.Groups["number"].Success)
        {
            if (!int.TryParse(m.Groups["number"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) || n <= 0)
                throw new McpArgumentException("ref's number must be 1 or more.");
            number = n;
        }
        return new McpRefQuery(m.Groups["owner"].Success ? m.Groups["owner"].Value : null, m.Groups["repo"].Value, number);
    }

    /// <summary>Whether a meeting's reference (<c>owner/repo#238</c>) is one this asks for.</summary>
    public bool Matches(string reference)
    {
        var hash = reference.LastIndexOf('#');
        var slash = reference.IndexOf('/', StringComparison.Ordinal);
        if (hash < 0 || slash < 0 || slash > hash)
            return false;
        return (Owner is null || string.Equals(reference[..slash], Owner, StringComparison.OrdinalIgnoreCase))
            && string.Equals(reference[(slash + 1)..hash], Repo, StringComparison.OrdinalIgnoreCase)
            && (Number is not { } n || string.Equals(reference[(hash + 1)..], n.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal));
    }

    public override string ToString() =>
        (Owner is null ? "" : Owner + "/") + Repo + (Number is { } n ? "#" + n.ToString(CultureInfo.InvariantCulture) : "");
}
