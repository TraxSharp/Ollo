using System.Globalization;

namespace Ollo.Context;

/// <summary>An issue or a pull request, as a meeting names it: <c>owner/repo#number</c>.</summary>
public sealed record ContextRef(string Owner, string Repo, int Number)
{
    public string Repository => $"{Owner}/{Repo}";

    /// <summary>Lower case, for telling two mentions of the same one apart (GitHub's names ignore case).</summary>
    public string Key => ToString().ToLowerInvariant();

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Owner}/{Repo}#{Number}");
}
