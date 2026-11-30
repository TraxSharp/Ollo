namespace Ollo.Auth;

/// <summary>
/// The two callers. Sync is the Mac's launchd job: it may announce a file, say it landed, and later fetch notes.
/// User is the person, through the dashboard. Neither may do the other's moves, so a stolen sync key cannot read or
/// discard a meeting.
/// </summary>
public static class OlloRoles
{
    public const string Sync = "Sync";

    public const string User = "User";

    /// <summary>The operations console's role. Only the user's key holds it.</summary>
    public const string Operator = "Operator";
}
