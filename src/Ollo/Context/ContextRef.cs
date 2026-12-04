using System.Globalization;
using System.Text.RegularExpressions;

namespace Ollo.Context;

/// <summary>
/// An issue or a pull request, as a meeting names it: <c>owner/repo#number</c>, or a Jira issue's key
/// (<c>WID-238</c>), kept as the project <c>WID</c> of the owner <see cref="JiraOwner"/>.
/// </summary>
public sealed partial record ContextRef(string Owner, string Repo, int Number)
{
    /// <summary>The owner Jira's projects are kept under: <c>jira/WID</c> is the project WID.</summary>
    public const string JiraOwner = "jira";

    public string Repository => $"{Owner}/{Repo}";

    /// <summary>Whether it is a Jira issue (<c>WID-238</c>).</summary>
    public bool IsJira => string.Equals(Owner, JiraOwner, StringComparison.Ordinal);

    /// <summary>Lower case, for telling two mentions of the same one apart (GitHub's names ignore case).</summary>
    public string Key => ToString().ToLowerInvariant();

    public override string ToString() =>
        IsJira ? string.Create(CultureInfo.InvariantCulture, $"{Repo}-{Number}") : string.Create(CultureInfo.InvariantCulture, $"{Owner}/{Repo}#{Number}");

    /// <summary>A Jira issue: its project's key (upper case) and number.</summary>
    public static ContextRef Jira(string project, int number) => new(JiraOwner, project.ToUpperInvariant(), number);

    [GeneratedRegex(@"^(?<owner>[^/#\s]+)/(?<repo>[^/#\s]+)#(?<number>\d{1,9})$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Written { get; }

    [GeneratedRegex(@"^(?<project>[A-Za-z][A-Za-z0-9_]{1,9})-(?<number>\d{1,9})$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex JiraKey { get; }

    /// <summary><c>owner/repo#238</c> or <c>WID-238</c> (any case); null for anything else, or a number below 1.</summary>
    public static ContextRef? Parse(string? text)
    {
        var t = text?.Trim() ?? "";
        if (Written.Match(t) is { Success: true } m && int.Parse(m.Groups["number"].Value, CultureInfo.InvariantCulture) is var n and > 0)
            return new ContextRef(m.Groups["owner"].Value, m.Groups["repo"].Value, n);
        if (JiraKey.Match(t) is { Success: true } j && int.Parse(j.Groups["number"].Value, CultureInfo.InvariantCulture) is var k and > 0)
            return Jira(j.Groups["project"].Value, k);
        return null;
    }
}
