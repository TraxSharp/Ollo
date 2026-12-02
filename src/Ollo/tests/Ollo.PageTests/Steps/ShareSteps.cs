using Ollo.PageTests.Support;
using static Microsoft.Playwright.Assertions;

namespace Ollo.PageTests.Steps;

/// <summary>Copy summary and Draft email: the clipboard, the mailto: link a browser opens, the Mac app's share menu.</summary>
[Binding]
public sealed class ShareSteps(PageWorld world)
{
    /// <summary>
    /// The clipboard's text of this type, as written: Chromium otherwise sanitizes HTML as it reads it back, which would
    /// hide markup the page put there.
    /// </summary>
    private const string ReadClipboard = """
        async (type) => {
          for (const item of await navigator.clipboard.read({ unsanitized: ["text/html"] }))
            if (item.types.includes(type)) return await (await item.getType(type)).text();
          return null;
        }
        """;

    [When(@"^\w+ copies the summary$")]
    public Task CopySummary() => Moves.Summary(world.Page).GetByRole(AriaRole.Button, new() { Name = "Copy summary" }).ClickAsync();

    [Then(@"^the clipboard's rich text has ""([^""]*)""$")]
    public async Task RichTextHas(string text) => Assert.That(await Clipboard("text/html").ConfigureAwait(false), Does.Contain(text));

    [Then(@"^the clipboard's rich text does not have ""([^""]*)""$")]
    public async Task RichTextHasNot(string text) => Assert.That(await Clipboard("text/html").ConfigureAwait(false), Does.Not.Contain(text));

    [Then(@"^the clipboard's plain text has ""([^""]*)""$")]
    public async Task PlainTextHas(string text) => Assert.That(await Clipboard("text/plain").ConfigureAwait(false), Does.Contain(text));

    [When(@"^\w+ drafts a follow-up email$")]
    public Task DraftEmail() => Moves.Panel(world.Page).GetByRole(AriaRole.Button, new() { Name = "Draft email" }).ClickAsync();

    [Then(@"^the browser is asked to open an email with the subject ""([^""]*)""$")]
    public async Task OpensAnEmail(string subject)
    {
        var link = await Moves.NextLink(world).ConfigureAwait(false);
        Assert.That(link, Does.StartWith("mailto:?"));
        Assert.That(Field("subject"), Is.EqualTo(subject));
    }

    [Then(@"^the email's body has ""([^""]*)""$")]
    public void BodyHas(string text) => Assert.That(Field("body"), Does.Contain(text));

    [Then(@"^the email's body does not have ""([^""]*)""$")]
    public void BodyHasNot(string text) => Assert.That(Field("body"), Is.Not.Null.And.Not.Contain(text));

    [Then(@"^the email has no body$")]
    public void NoBody() => Assert.That(Field("body"), Is.Null);

    [Then(@"^the Mac app is asked to share ""([^""]*)""$")]
    public async Task AskedToShare(string title)
    {
        var share = await Moves.NextMessage(world, "share").ConfigureAwait(false);
        Assert.That(share.GetProperty("title").GetString(), Is.EqualTo(title));
    }

    [Then(@"^the shared text has ""([^""]*)""$")]
    public void SharedHas(string text) => Assert.That(world.Messages["share"].GetProperty("text").GetString(), Does.Contain(text));

    [Then(@"^the shared text does not have ""([^""]*)""$")]
    public void SharedHasNot(string text) => Assert.That(world.Messages["share"].GetProperty("text").GetString(), Does.Not.Contain(text));

    [Then(@"^the browser is not asked to open a link$")]
    public async Task NoLink() => Assert.That(await Moves.Opened(world.Page).ConfigureAwait(false), Is.Empty);

    private async Task<string?> Clipboard(string type)
    {
        // The page shows it copied once the clipboard has it.
        await Expect(Moves.Summary(world.Page).GetByText("Copied", new() { Exact = false }).Or(Moves.Said(world.Page, "clipboard"))).ToBeVisibleAsync().ConfigureAwait(false);
        return await world.Page.EvaluateAsync<string?>(ReadClipboard, type).ConfigureAwait(false);
    }

    /// <summary>A field of the last mailto: link, decoded; null when the link has none.</summary>
    private string? Field(string name)
    {
        var link = world.Link ?? throw new InvalidOperationException("No link was opened.");
        var query = link[(link.IndexOf('?', StringComparison.Ordinal) + 1)..];
        return query.Split('&')
            .Select(p => p.Split('=', 2))
            .Where(p => string.Equals(p[0], name, StringComparison.Ordinal))
            .Select(p => Uri.UnescapeDataString(p[1]).Replace("\r\n", "\n", StringComparison.Ordinal))
            .FirstOrDefault();
    }
}
