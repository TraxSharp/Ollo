namespace Ollo.Context;

/// <summary>
/// Context sources (<c>Ollo:Context:*</c>): outside services a live meeting looks things up in when an issue or a pull
/// request is mentioned ("PR 238 in WidgetShop"). Each is off until it is set up. What goes out is only the reference
/// (owner, repository, number) and the source's own sign-in, never the transcript: references are found here, without
/// a model (<see cref="ContextSpotter"/>).
/// </summary>
public sealed class ContextOptions
{
    /// <summary>
    /// Spoken names for repositories, for names speech recognition gets wrong or people shorten:
    /// <c>shopfront=acme/WidgetShop;the app=me/Ollo</c>. Added to what the sources know.
    /// </summary>
    public string Aliases { get; set; } = "";

    public GitHubContextOptions GitHub { get; set; } = new();

    public JiraContextOptions Jira { get; set; } = new();

    /// <summary>
    /// Context servers (<c>Ollo:Context:Servers:0:Url</c>, <c>…:1:Url</c>): trackers that speak Ollo's context server
    /// protocol (docs/context-servers.md), one source each.
    /// </summary>
    public IReadOnlyList<ContextServerOptions> Servers { get; set; } = [];
}
