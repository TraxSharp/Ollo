namespace Ollo.Trains.Vault.Junctions;

/// <summary>A vault's git remote as the app keeps and shows it.</summary>
internal static class Remotes
{
    /// <summary>
    /// The remote without any <c>user[:password]@</c> in a <c>scheme://</c> URL, where an access token is sometimes
    /// written: that stays in git's own config. An scp-style <c>git@host:path</c> is kept as it is, since its user is
    /// not a secret.
    /// </summary>
    public static string WithoutCredentials(string remote)
    {
        var scheme = remote.IndexOf("://", StringComparison.Ordinal);
        if (scheme <= 0 || !remote[..scheme].All(c => char.IsAsciiLetterOrDigit(c) || c is '+' or '-' or '.'))
            return remote;
        var start = scheme + 3;
        var end = remote.IndexOfAny(['/', '?', '#'], start);
        if (end < 0)
            end = remote.Length;
        var at = remote.LastIndexOf('@', end - 1, end - start);
        return at < start ? remote : string.Concat(remote.AsSpan(0, start), remote.AsSpan(at + 1));
    }
}
