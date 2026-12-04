namespace Ollo.Context;

/// <summary>Jira Cloud (<c>Ollo:Context:Jira:*</c>): on when it has a site, an email and an API token.</summary>
public sealed class JiraContextOptions
{
    /// <summary>The site: <c>https://acme.atlassian.net</c>.</summary>
    public string Url { get; set; } = "";

    /// <summary>The Atlassian account's email, which the API token belongs to.</summary>
    public string Email { get; set; } = "";

    /// <summary>
    /// An Atlassian API token (id.atlassian.com → Security → API tokens). A secret: from the keys folder or the Mac
    /// app's stdin (<c>Jira=</c>), never logged or shown.
    /// </summary>
    public string? Token { get; set; }

    /// <summary>The projects whose issues may be named, by key, separated by <c>;</c> (<c>WID;SHOP</c>); empty: every project the account sees.</summary>
    public string Projects { get; set; } = "";
}
