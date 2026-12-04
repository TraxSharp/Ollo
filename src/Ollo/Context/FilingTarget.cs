using System.Globalization;

namespace Ollo.Context;

/// <summary>
/// Where filed work goes: an issue or pull request the meeting was about (<see cref="Ref"/>: a comment, a decision on
/// it), or a repository (<see cref="Repository"/>: a new issue, a new idea). Exactly one is set.
/// </summary>
public sealed record FilingTarget
{
    public ContextRef? Ref { get; init; }

    public KnownRepository? Repository { get; init; }

    /// <summary><c>owner/repo#12</c> or <c>owner/repo</c>, as the page names it.</summary>
    public override string ToString() => Ref?.ToString() ?? Repository?.Repository ?? "";

    /// <summary>
    /// <c>owner/repo#12</c> is a reference, <c>owner/repo</c> a repository; null for anything else (no other host, no
    /// spaces, a number above 0).
    /// </summary>
    public static FilingTarget? Parse(string? text)
    {
        var t = text?.Trim() ?? "";
        if (t.Length is 0 or > 200 || t.Any(char.IsWhiteSpace))
            return null;
        if (ContextRef.Parse(t) is { IsJira: true } issue)
            return new FilingTarget { Ref = issue };
        var hash = t.IndexOf('#', StringComparison.Ordinal);
        var repository = hash < 0 ? t : t[..hash];
        if (repository.Split('/') is not [var owner, var repo] || owner.Length == 0 || repo.Length == 0)
            return null;
        if (hash < 0)
            return new FilingTarget { Repository = new KnownRepository(owner, repo) };
        return int.TryParse(t[(hash + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0
            ? new FilingTarget { Ref = new ContextRef(owner, repo, number) }
            : null;
    }
}
