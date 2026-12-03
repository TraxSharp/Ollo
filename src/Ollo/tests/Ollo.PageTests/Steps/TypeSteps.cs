using Ollo.PageTests.Support;
using static Microsoft.Playwright.Assertions;

namespace Ollo.PageTests.Steps;

/// <summary>Meeting types: a project's (its ⋯ menu), a meeting's (its Details), Ada's own (Settings), and the summary's sections.</summary>
[Binding]
public sealed class TypeSteps(PageWorld world)
{
    [When(@"^\w+ makes ""([^""]*)"" a project of (.+) meetings$")]
    public async Task ProjectType(string project, string type)
    {
        var page = world.Page;
        await page.GetByRole(AriaRole.Button, new() { Name = $"{project} options", Exact = true }).ClickAsync().ConfigureAwait(false);
        await page.GetByRole(AriaRole.Button, new() { Name = "Meeting type: " }).ClickAsync().ConfigureAwait(false);
        await page.GetByLabel($"Meeting type for {project}").SelectOptionAsync(new SelectOptionValue { Label = type }).ConfigureAwait(false);
        await Expect(page.Locator("nav.sidebar .nav-main").Filter(new() { HasText = project })).ToHaveAttributeAsync("title", $"Its meetings are {type} unless one says otherwise").ConfigureAwait(false);
    }

    [When(@"^\w+ gives the meeting the type ""([^""]*)""$")]
    public async Task MeetingType(string type)
    {
        var form = Moves.Details(world.Page).Locator(".meeting-form");
        await form.GetByLabel("Meeting type").SelectOptionAsync(new SelectOptionValue { Label = type }).ConfigureAwait(false);
        await Expect(form.Locator(".status")).ToHaveTextAsync("Type saved").ConfigureAwait(false);
    }

    [Then(@"^the meeting's types include ""([^""]*)""$")]
    public Task TypesInclude(string type) =>
        Expect(Moves.Details(world.Page).Locator(".meeting-form").GetByLabel("Meeting type").Locator("option").GetByText(type, new() { Exact = true })).ToHaveCountAsync(1);

    [When(@"^\w+ makes the type ""([^""]*)"" with the section ""([^""]*)"" for ""([^""]*)""$")]
    public async Task MakeType(string name, string section, string instruction)
    {
        var page = world.Page;
        await page.GetByRole(AriaRole.Button, new() { Name = "New type", Exact = true }).ClickAsync().ConfigureAwait(false);
        var draft = page.Locator("fieldset.type-draft").Last;
        await draft.GetByLabel("Type name").FillAsync(name).ConfigureAwait(false);
        await draft.GetByRole(AriaRole.Textbox, new() { Name = "Section", Exact = true }).FillAsync(section).ConfigureAwait(false);
        await draft.GetByLabel("What goes there").FillAsync(instruction).ConfigureAwait(false);
        var save = page.GetByRole(AriaRole.Button, new() { Name = "Save types", Exact = true });
        await save.ClickAsync().ConfigureAwait(false);
        await Expect(save).ToBeDisabledAsync().ConfigureAwait(false);
    }

    [Then(@"^the summary offers ""([^""]*)""$")]
    public Task Offers(string text) => Expect(Moves.Summary(world.Page).Locator(".type-offer button")).ToHaveTextAsync(text);

    /// <summary>Once the last summary has freed the model (the host's next health check, run now rather than waited for).</summary>
    [When(@"^\w+ summarizes it again as offered$")]
    public async Task SummarizeAgain()
    {
        await world.Library.CheckTheModel().ConfigureAwait(false);
        await Moves.Summary(world.Page).Locator(".type-offer button").ClickAsync().ConfigureAwait(false);
    }

    [Then(@"^the summary no longer offers to summarize again$")]
    public Task NoOffer() => Expect(Moves.Summary(world.Page).Locator(".type-offer")).ToHaveCountAsync(0);

    /// <summary>A heading of the summary, and a point in the list under it. A new summary can take a while.</summary>
    [Then(@"^the summary has the section ""([^""]*)"" with ""([^""]*)""$")]
    public Task Section(string name, string point) =>
        Expect(Moves.Summary(world.Page).Locator($"xpath=.//h3[normalize-space()='{name}']/following::ul[1]/li").GetByText(point, new() { Exact = true }))
            .ToBeVisibleAsync(new() { Timeout = Moves.Slow });
}
