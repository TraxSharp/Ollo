using System.Text.RegularExpressions;

namespace Ollo.Trains.Vault.Junctions;

/// <summary>A vault's git remote as the app keeps and shows it.</summary>
internal static partial class Remotes
{
    /// <summary>
    /// The remote without any <c>user[:password]@</c> in a <c>scheme://</c> URL, where an access token is sometimes
    /// written: that stays in git's own config. An scp-style <c>git@host:path</c> is kept as it is, since its user is
    /// not a secret.
    /// </summary>
    /// <remarks>
    /// A token should be percent-encoded there, but one with a bare <c>/</c>, <c>?</c> or <c>#</c> cuts the URL's
    /// authority short (<c>https://me:ab/cd@host/notes.git</c>), and what is left before the first of them is no host.
    /// Then everything up to the first <c>@</c> that a host follows is taken for the user and token. An <c>@</c> after
    /// a real host (<c>https://host/notes@v2.git</c>) is the path's.
    /// </remarks>
    public static string WithoutCredentials(string remote)
    {
        var scheme = remote.IndexOf("://", StringComparison.Ordinal);
        if (scheme <= 0 || !remote[..scheme].All(c => char.IsAsciiLetterOrDigit(c) || c is '+' or '-' or '.'))
            return remote;
        var start = scheme + 3;
        var end = AuthorityEnd(remote, start);
        var at = remote.LastIndexOf('@', end - 1, end - start);
        var host = remote[(Math.Max(at, start - 1) + 1)..end];
        if (at >= start ? HostAndPort.IsMatch(host) : LikelyHost(host))
            return at < start ? remote : Without(remote, start, at);
        for (var later = remote.IndexOf('@', end); later >= 0; later = remote.IndexOf('@', later + 1))
            if (LikelyHost(remote[(later + 1)..AuthorityEnd(remote, later + 1)]))
                return Without(remote, start, later);
        return at < start ? remote : Without(remote, start, at);
    }

    private static int AuthorityEnd(string remote, int from)
    {
        var end = remote.IndexOfAny(['/', '?', '#'], from);
        return end < 0 ? remote.Length : end;
    }

    private static string Without(string remote, int start, int at) => string.Concat(remote.AsSpan(0, start), remote.AsSpan(at + 1));

    /// <summary>A host a git server is reached at: a name with a dot, <c>localhost</c>, an IPv6 address, or any of them with a port.</summary>
    private static bool LikelyHost(string authority)
    {
        var match = HostAndPort.Match(authority);
        return match.Success
            && (match.Groups["port"].Success
                || authority.StartsWith('[')
                || authority.Contains('.', StringComparison.Ordinal)
                || string.Equals(authority, "localhost", StringComparison.OrdinalIgnoreCase));
    }

    [GeneratedRegex(@"^(\[[0-9A-Fa-f:.]+\]|[A-Za-z0-9._~%-]+)(?<port>:[0-9]+)?$", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex HostAndPort { get; }
}
