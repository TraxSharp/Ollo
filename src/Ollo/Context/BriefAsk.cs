namespace Ollo.Context;

/// <summary>What a brief is asked for: every repository, or only the ones in focus (<c>owner/repo</c>, any case).</summary>
public sealed record BriefAsk(IReadOnlyList<string> Repositories)
{
    public static readonly BriefAsk Everything = new([]);

    /// <summary>Whether <paramref name="repository"/> (<c>owner/repo</c>) is one asked for; any is, when none is named.</summary>
    public bool Wants(string? repository) =>
        Repositories.Count == 0 || (repository is not null && Repositories.Any(r => string.Equals(r, repository, StringComparison.OrdinalIgnoreCase)));

    /// <summary>The same ask, the same key: lower case, sorted, for keeping an answer.</summary>
    public string Key => string.Join(' ', Repositories.Select(r => r.Trim().ToLowerInvariant()).Order(StringComparer.Ordinal));
}
