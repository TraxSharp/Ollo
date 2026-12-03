using Ollo.PageTests.Support;
using static Microsoft.Playwright.Assertions;

namespace Ollo.PageTests.Steps;

/// <summary>
/// The opt-in cloud model as the page shows it (scenarios tagged @cloud): the sidebar's plain "(cloud)", what wrote a
/// summary, a project kept local, and the agreement and key in Settings.
/// </summary>
[Binding]
public sealed class CloudSteps(PageWorld world)
{
    private ILocator Models => world.Page.Locator("nav.sidebar .models");

    [Given(@"^Ollo has checked its models$")]
    public Task Checked() => world.Library.CheckTheModel();

    [Given(@"^\w+ has a project ""([^""]*)"" kept local$")]
    public async Task AKeptProject(string name)
    {
        world.Projects[name] = await world.Library.Project(name).ConfigureAwait(false);
        await world.Library.KeepLocal(world.Projects[name], keepLocal: true).ConfigureAwait(false);
    }

    [Then(@"^the sidebar says ""([^""]*)""$")]
    public Task SidebarSays(string text) => Expect(Models).ToContainTextAsync(text);

    /// <summary>The model's line in the sidebar's status, with the "cloud" pill beside it.</summary>
    [Then(@"^the sidebar says ""([^""]*)"", marked cloud$")]
    public async Task SidebarSaysCloud(string text)
    {
        var row = Models.Locator(".model-row").Filter(new() { Has = world.Page.Locator(".status-text", new() { HasTextString = text }) });
        await Expect(row.Locator(".status-text")).ToHaveTextAsync(text).ConfigureAwait(false);
        await Expect(row.Locator(".pill.cloud")).ToHaveTextAsync("cloud").ConfigureAwait(false);
    }

    [Then(@"^the sidebar doesn't mention the cloud$")]
    public async Task NoCloud()
    {
        await Expect(world.Page.Locator("nav.sidebar")).ToBeVisibleAsync().ConfigureAwait(false);
        await Expect(world.Page.Locator("nav.sidebar")).Not.ToContainTextAsync("cloud").ConfigureAwait(false);
    }

    [When(@"^\w+ turns on Keep local for ""([^""]*)""$")]
    public async Task TurnOnKeepLocal(string project)
    {
        var page = world.Page;
        await page.GetByRole(AriaRole.Button, new() { Name = $"{project} options", Exact = true }).ClickAsync().ConfigureAwait(false);
        await page.GetByRole(AriaRole.Button, new() { Name = "Keep local: off (turn on)", Exact = true }).ClickAsync().ConfigureAwait(false);
    }

    [Then(@"^""([^""]*)"" is marked local$")]
    public async Task MarkedLocal(string project)
    {
        var item = world.Page.Locator("nav.sidebar .nav-main").Filter(new() { HasText = project });
        await Expect(item.Locator(".nav-badge")).ToHaveTextAsync("local").ConfigureAwait(false);
        await Expect(item).ToHaveAttributeAsync("title", "Keep local: its meetings never go to the cloud model").ConfigureAwait(false);
    }

    /// <summary>The meeting's Details: "Written by", then the model and where it ran.</summary>
    [Then(@"^the summary says it was written (in the cloud|locally)$")]
    public async Task WrittenWhere(string where)
    {
        var details = Moves.Details(world.Page);
        await Expect(details.GetByText("Written by", new() { Exact = true })).ToBeVisibleAsync().ConfigureAwait(false);
        await Expect(details.Locator(".written-by")).ToContainTextAsync(string.Equals(where, "locally", StringComparison.Ordinal)
            ? "on your own model server (local)"
            : "claude-opus-5-5 in the cloud (Claude)").ConfigureAwait(false);
    }

    [Then(@"^the cloud model was never sent ""([^""]*)""$")]
    public void NeverSent(string text)
    {
        var cloud = world.Host.Cloud ?? throw new InvalidOperationException("Not a @cloud scenario.");
        Assert.That(cloud.Requests.Select(r => r.Body), Has.None.Contains(text), "a Keep-local meeting reached the cloud model");
    }

    [When(@"^\w+ opens every setting Ollo runs with$")]
    public Task OpenAdvanced() => world.Page.GetByText("Advanced: every setting Ollo runs with").ClickAsync();

    [Then(@"^the setting ""([^""]*)"" is ""([^""]*)""$")]
    public Task Setting(string name, string value) =>
        Expect(world.Page.Locator(".settings-table tr").Filter(new() { Has = world.Page.Locator("th", new() { HasTextString = name }) }).First.Locator(".setting-value"))
            .ToHaveTextAsync(value);

    [Then(@"^the page never shows the cloud model's key$")]
    public Task NoKey() => Expect(world.Page.Locator("body")).Not.ToContainTextAsync(PageHost.CloudKey);
}
