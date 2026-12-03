namespace Ollo.Context;

/// <summary>GitHub (<c>Ollo:Context:GitHub:*</c>): on when it has a token.</summary>
public sealed class GitHubContextOptions
{
    /// <summary>
    /// A GitHub token that can read the repositories (such as <c>gh auth token</c>'s). A secret: from the keys folder or
    /// the Mac app's stdin (<c>GitHub=</c>), never logged or shown.
    /// </summary>
    public string? Token { get; set; }

    /// <summary>
    /// The accounts and organizations whose repositories may be named, separated by <c>;</c> (such as
    /// <c>acme;me</c>); empty: every repository the token's person owns, works on or is a member's.
    /// </summary>
    public string Owners { get; set; } = "";

    /// <summary>The API's address; GitHub Enterprise Server's is <c>https://github.example.com/api</c>.</summary>
    public string ApiUrl { get; set; } = "https://api.github.com";
}
