using System.Text.Json;
using Ollo.PageTests.Support;
using static Microsoft.Playwright.Assertions;

namespace Ollo.PageTests.Steps;

/// <summary>The task app picked in Settings, the buttons that send action items to it, and the Mac app's Reminders.</summary>
[Binding]
public sealed class TaskAppSteps(PageWorld world)
{
    [When(@"^\w+ chooses (.+) as (?:her|his|their) task app$")]
    public async Task ChooseTaskApp(string app)
    {
        await Moves.Views(world.Page).GetByRole(AriaRole.Button, new() { Name = "Settings", Exact = true }).ClickAsync().ConfigureAwait(false);
        await world.Page.Locator(".task-app-picker select").SelectOptionAsync(new SelectOptionValue { Label = app }).ConfigureAwait(false);
    }

    [When(@"^\w+ sends the action item ""([^""]*)"" to (.+)$")]
    public Task SendOne(string task, string app) =>
        Moves.Summary(world.Page).Locator("li").Filter(new() { HasText = task }).GetByTitle($"Send to {app}", new() { Exact = true }).ClickAsync();

    [When(@"^\w+ sends the open items to (.+)$")]
    public Task SendOpen(string app) =>
        Moves.Summary(world.Page).GetByRole(AriaRole.Button, new() { Name = $"Send open items to {app}", Exact = true }).ClickAsync();

    [Then(@"^the browser is asked to open a link starting ""([^""]*)""$")]
    public async Task OpensALink(string start) => Assert.That(await Moves.NextLink(world).ConfigureAwait(false), Does.StartWith(start));

    [Then(@"^the link carries ""([^""]*)""$")]
    public void LinkCarries(string text) => Assert.That(Uri.UnescapeDataString(world.Link ?? ""), Does.Contain(text));

    /// <summary>Things' JSON link: one to-do per task, in order.</summary>
    [Then(@"^the link carries the to-dos ""([^""]*)""$")]
    public void LinkCarriesToDos(string titles)
    {
        var link = world.Link ?? "";
        using var data = JsonDocument.Parse(Uri.UnescapeDataString(link[(link.IndexOf("data=", StringComparison.Ordinal) + 5)..]));
        Assert.That(data.RootElement.EnumerateArray().Select(t => t.GetProperty("type").GetString()), Has.All.EqualTo("to-do"));
        Assert.That(data.RootElement.EnumerateArray().Select(t => t.GetProperty("attributes").GetProperty("title").GetString()), Is.EqualTo(titles.Split(", ")));
    }

    [Then(@"^each action item can be sent to (.+)$")]
    public async Task EachCanBeSent(string app)
    {
        var summary = Moves.Summary(world.Page);
        var list = summary.Locator("xpath=.//h3[normalize-space()='Action items']/following-sibling::ul[1]/li");
        await Expect(list.First).ToBeVisibleAsync().ConfigureAwait(false);
        var items = await list.CountAsync().ConfigureAwait(false);
        Assert.That(items, Is.GreaterThan(1));
        await Expect(summary.GetByTitle($"Send to {app}", new() { Exact = true })).ToHaveCountAsync(items).ConfigureAwait(false);
    }

    [Then(@"^the open items can't be sent to (.+) at once$")]
    public Task NotAtOnce(string app) =>
        Expect(Moves.Summary(world.Page).GetByRole(AriaRole.Button, new() { Name = $"Send open items to {app}" })).ToHaveCountAsync(0);

    [Then(@"^the task apps offered are ""([^""]*)""$")]
    public Task Offered(string apps) => Expect(world.Page.Locator(".task-app-picker select option")).ToHaveTextAsync(apps.Split(", "));

    [Then(@"^the Mac app is asked to add (\d+) reminders?$")]
    public async Task AskedToAdd(int count)
    {
        var request = await Moves.NextMessage(world, "reminders").ConfigureAwait(false);
        Assert.That(request.GetProperty("items").GetArrayLength(), Is.EqualTo(count));
    }

    [Then(@"^the first reminder is ""([^""]*)"", owned by ""([^""]*)""$")]
    public void FirstReminder(string title, string owner)
    {
        var first = world.Messages["reminders"].GetProperty("items")[0];
        Assert.That(first.GetProperty("title").GetString(), Is.EqualTo(title));
        Assert.That(first.GetProperty("notes").GetString(), Does.StartWith($"Owner: {owner}\n").And.Contain("/?meeting="));
    }

    [When(@"^the Mac app has added (\d+) reminders?$")]
    public Task Added(int count) => world.Page.EvaluateAsync("r => window.olloRemindersDone && window.olloRemindersDone(r)", new { added = count });

    [When(@"^the Mac app answers that ""([^""]*)""$")]
    public Task Refused(string error) => world.Page.EvaluateAsync("r => window.olloRemindersDone && window.olloRemindersDone(r)", new { error });
}
