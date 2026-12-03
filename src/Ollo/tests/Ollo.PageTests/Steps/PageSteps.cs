using Ollo.PageTests.Support;
using static Microsoft.Playwright.Assertions;

namespace Ollo.PageTests.Steps;

/// <summary>Opening the page, a meeting and Settings, and what any of them says.</summary>
[Binding]
public sealed partial class PageSteps(PageWorld world)
{
    [When(@"^\w+ opens Ollo$")]
    public Task OpenOllo() => Moves.Open(world);

    [When(@"^\w+ opens the meeting ""([^""]*)""$")]
    public Task OpenMeeting(string title) => Moves.OpenMeeting(world, title);

    [When(@"^\w+ opens Settings$")]
    public Task OpenSettings() =>
        Moves.Views(world.Page).GetByRole(AriaRole.Button, new() { Name = "Settings", Exact = true }).ClickAsync();

    [When(@"^\w+ opens the ""([^""]*)"" settings$")]
    public async Task OpenSettingsSection(string section)
    {
        await OpenSettings().ConfigureAwait(false);
        await world.Page.GetByRole(AriaRole.Navigation, new() { Name = "Settings sections" }).GetByRole(AriaRole.Button, new() { Name = section, Exact = true }).ClickAsync().ConfigureAwait(false);
        await Expect(world.Page.Locator(".settings-body h1")).ToHaveTextAsync(section).ConfigureAwait(false);
    }

    [When(@"^\w+ goes to (Home|Meetings|Action items|Decisions|Ask)$")]
    public Task GoTo(string view) => Moves.GoTo(world.Page, view);

    [When(@"^\w+ goes back$")]
    public Task GoBack() => Moves.Panel(world.Page).Locator("button.back").ClickAsync();

    /// <summary>The page opens on Home: the view marked in the sidebar, a greeting as its heading.</summary>
    [Then(@"^\w+ sees Home$")]
    public async Task SeesHome()
    {
        await Expect(Moves.View(world.Page, "Home")).ToHaveAttributeAsync("aria-current", "page").ConfigureAwait(false);
        await Expect(world.Page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToHaveTextAsync(Greeting).ConfigureAwait(false);
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"^Good (?:morning|afternoon|evening)$", System.Text.RegularExpressions.RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial System.Text.RegularExpressions.Regex Greeting { get; }

    [Then(@"^\w+ is not asked for (?:her|his|their) key$")]
    public Task NotAskedForTheKey() => Expect(world.Page.GetByLabel("Ollo user key")).ToHaveCountAsync(0);

    [Then(@"^the page says ""([^""]*)""$")]
    public Task PageSays(string text) => Expect(Moves.Said(world.Page, text)).ToBeVisibleAsync();

    [Then(@"^the summary says ""([^""]*)""$")]
    public Task SummarySays(string text) => Expect(Moves.Summary(world.Page)).ToContainTextAsync(text);

    [Then(@"^the summary has the (?:decision|action item) ""([^""]*)""$")]
    public Task SummaryLists(string text) =>
        Expect(Moves.Summary(world.Page).Locator("li").Filter(new() { HasText = text }).First).ToBeVisibleAsync();

    [Then(@"^the window itself doesn't scroll$")]
    public async Task WindowStill()
    {
        var overflow = await world.Page.EvaluateAsync<int>("() => document.scrollingElement.scrollHeight - window.innerHeight").ConfigureAwait(false);
        Assert.That(overflow, Is.LessThanOrEqualTo(0), "the window scrolls: its content is taller than the window");
    }

    [Then(@"^the (list|open meeting) scrolls on its own$")]
    public async Task ColumnScrolls(string column)
    {
        var selector = string.Equals(column, "list", StringComparison.Ordinal) ? ".view-body" : "article.meeting .meeting-body";
        var scrolls = await world.Page.Locator(selector).EvaluateAsync<bool>(
            "e => e.scrollHeight > e.clientHeight && ['auto', 'scroll'].includes(getComputedStyle(e).overflowY)").ConfigureAwait(false);
        Assert.That(scrolls, Is.True, $"the {column} doesn't scroll by itself");
    }
}
