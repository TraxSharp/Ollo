using System.Globalization;
using Ollo.PageTests.Support;
using static Microsoft.Playwright.Assertions;

namespace Ollo.PageTests.Steps;

/// <summary>Home, Action items, Decisions and Settings' sections, as the sidebar opens them.</summary>
[Binding]
public sealed class ViewSteps(PageWorld world)
{
    private ILocator Needs => world.Page.GetByRole(AriaRole.Region, new() { Name = "Needs you" });

    private ILocator Need(string kind, string title) =>
        Needs.Locator($"li.need.{kind}").Filter(new() { Has = world.Page.Locator("strong", new() { HasTextString = title }) });

    private ILocator ActionTable => world.Page.GetByRole(AriaRole.Table, new() { Name = "Action items" });

    private ILocator ActionRow(string task) => ActionTable.Locator($"[role=row][data-task=\"{task}\"]");

    [Then(@"^Sync is beside Record at the top of the sidebar$")]
    public async Task SyncBesideRecord()
    {
        var top = world.Page.Locator("nav.sidebar > .toolbar");
        await Expect(top.GetByRole(AriaRole.Button, new() { Name = "Sync details", Exact = true })).ToBeVisibleAsync(new() { Timeout = Moves.Slow }).ConfigureAwait(false);
        await Expect(top.Locator(".split.sync .split-main")).ToContainTextAsync("Sync").ConfigureAwait(false);
        await Expect(world.Page.Locator("nav.sidebar .status")).Not.ToContainTextAsync("Notes").ConfigureAwait(false);
    }

    [Then(@"^Home needs \w+ to review ""([^""]*)""$")]
    public async Task NeedsReview(string title)
    {
        var need = Need("review", title);
        await Expect(need).ToBeVisibleAsync(new() { Timeout = Moves.Slow }).ConfigureAwait(false);
        await Expect(need.Locator(".pill")).ToHaveTextAsync("Review").ConfigureAwait(false);
    }

    [Then(@"^Home doesn't need \w+ to review ""([^""]*)""$")]
    public Task NoReview(string title) => Expect(Need("review", title)).ToHaveCountAsync(0);

    [Then(@"^Home's recent meetings include ""([^""]*)""$")]
    public Task Recent(string title) =>
        Expect(world.Page.GetByRole(AriaRole.Region, new() { Name = "Recent meetings" }).Locator(".recent-title strong").GetByText(title, new() { Exact = true })).ToBeVisibleAsync();

    [Then(@"^\w+'s action items on Home include ""([^""]*)""$")]
    public Task HomeActions(string task) =>
        Expect(world.Page.GetByRole(AriaRole.Complementary, new() { Name = "Your action items" }).Locator(".row-text").GetByText(task, new() { Exact = true })).ToBeVisibleAsync();

    [When(@"^\w+ reviews ""([^""]*)"" from Home$")]
    public Task ReviewFromHome(string title) => Need("review", title).GetByRole(AriaRole.Button, new() { Name = "Review", Exact = true }).ClickAsync();

    [When(@"^\w+ puts off reviewing ""([^""]*)""$")]
    public async Task PutOff(string title)
    {
        var need = Need("review", title);
        await Expect(need).ToBeVisibleAsync(new() { Timeout = Moves.Slow }).ConfigureAwait(false);
        await need.GetByRole(AriaRole.Button, new() { Name = "Later", Exact = true }).ClickAsync().ConfigureAwait(false);
    }

    [Then(@"^the review of ""([^""]*)"" opens$")]
    public Task ReviewOpens(string title) => Expect(world.Page.GetByRole(AriaRole.Dialog, new() { Name = $"Review {title}" })).ToBeVisibleAsync();

    [Then(@"^the Mac app is asked for the next calendar event$")]
    public async Task AskedForNext() => Assert.That((await Moves.NextMessage(world, "calendarNext").ConfigureAwait(false)).GetBoolean(), Is.True);

    /// <summary>As the Mac app answers (MainWindow.swift, sendCalendarNext): the event CalendarChoice.next picks.</summary>
    [When(@"^the Mac app answers that the next event is ""([^""]*)"" in (\d+) minutes$")]
    public async Task AnswerNext(string title, int minutes)
    {
        var start = TimeProvider.System.GetUtcNow().AddMinutes(minutes).AddSeconds(20);
        var calendarEvent = new
        {
            title,
            start = start.ToString("O", CultureInfo.InvariantCulture),
            end = start.AddMinutes(30).ToString("O", CultureInfo.InvariantCulture),
            attendees = new[] { new { name = "Grace Hopper", email = "grace@example.com" } },
            calendar = "Work",
        };
        await world.Page.EvaluateAsync("e => window.olloCalendarNext && window.olloCalendarNext(e)", calendarEvent).ConfigureAwait(false);
    }

    [Then(@"^Home shows ""([^""]*)"" next on the calendar, ""([^""]*)""$")]
    public async Task NextShown(string title, string when)
    {
        var card = world.Page.GetByRole(AriaRole.Region, new() { Name = "Next on your calendar" });
        await Expect(card).ToContainTextAsync(title).ConfigureAwait(false);
        await Expect(card).ToContainTextAsync($"Next on your calendar · {when}").ConfigureAwait(false);
        await Expect(card).ToContainTextAsync("Grace Hopper").ConfigureAwait(false);
    }

    [When(@"^\w+ records it from Home$")]
    public async Task RecordFromHome()
    {
        await world.Page.GetByRole(AriaRole.Region, new() { Name = "Next on your calendar" }).GetByRole(AriaRole.Button, new() { Name = "Record", Exact = true }).ClickAsync().ConfigureAwait(false);
        await Expect(world.Page.Locator("button.rec-stop")).ToBeVisibleAsync().ConfigureAwait(false);
        world.RecordingSince = TimeProvider.System.GetTimestamp();
    }

    [Then(@"^the live view shows ""([^""]*)""$")]
    public Task LiveShows(string text) => Expect(world.Page.GetByRole(AriaRole.Region, new() { Name = "Live", Exact = true })).ToContainTextAsync(text);

    /// <summary>The items listed, in order, by their text.</summary>
    [Then(@"^the action items are ""([^""]*)""$")]
    public Task ActionsAre(string tasks) => Expect(ActionTable.Locator(".item-text")).ToHaveTextAsync(tasks.Split(", "), new() { Timeout = Moves.Slow });

    [Then(@"^""([^""]*)"" is from ""([^""]*)""$")]
    public Task From(string task, string title) => Expect(ActionRow(task).Locator(".cell-from")).ToHaveTextAsync(title);

    [When(@"^\w+ ticks off ""([^""]*)""$")]
    public Task Tick(string task) => ActionRow(task).GetByRole(AriaRole.Checkbox).ClickAsync();

    [When(@"^\w+ shows the done action items$")]
    public Task ShowDone() => world.Page.GetByRole(AriaRole.Tab, new() { Name = "Done", Exact = true }).ClickAsync();

    [When(@"^\w+ shows everyone's action items$")]
    public Task ShowEveryone() => world.Page.GetByRole(AriaRole.Tablist, new() { Name = "Which action items" }).GetByRole(AriaRole.Tab, new() { NameString = "Everyone" }).ClickAsync();

    [When(@"^\w+ opens where ""([^""]*)"" came from$")]
    public Task OpenFrom(string task) => ActionRow(task).Locator(".cell-from button").ClickAsync();

    [Then(@"^the meeting ""([^""]*)"" is open$")]
    public Task MeetingOpen(string title) => Expect(Moves.Panel(world.Page).Locator(".print-head h1")).ToHaveTextAsync(title);

    [Then(@"^the decisions include ""([^""]*)"" from ""([^""]*)""$")]
    public Task DecisionFrom(string decision, string title) =>
        Expect(DecisionRow(decision, title)).ToHaveCountAsync(1, new() { Timeout = Moves.Slow });

    [When(@"^\w+ opens ""([^""]*)"" from the decisions$")]
    public Task OpenFromDecisions(string title) =>
        world.Page.GetByRole(AriaRole.Table, new() { Name = "Decisions" }).Locator(".cell-from button").GetByText(title, new() { Exact = true }).First.ClickAsync();

    [Then(@"^the settings sections are ""([^""]*)""$")]
    public Task Sections(string names) =>
        Expect(world.Page.GetByRole(AriaRole.Navigation, new() { Name = "Settings sections" }).GetByRole(AriaRole.Button)).ToHaveTextAsync(names.Split(", "));

    [Then(@"^the models offered are ""([^""]*)""$")]
    public async Task ModelsOffered(string names)
    {
        var choices = world.Page.Locator(".settings .radio strong");
        var expected = names.Split(", ");
        await Expect(choices).ToHaveCountAsync(expected.Length).ConfigureAwait(false);
        for (var i = 0; i < expected.Length; i++)
            await Expect(choices.Nth(i)).ToContainTextAsync(expected[i]).ConfigureAwait(false);
        // Each one but the first sends meetings away, and says so.
        await Expect(world.Page.Locator(".settings .radio strong .pill")).ToHaveTextAsync(expected.Skip(1).Select(_ => "cloud").ToArray()).ConfigureAwait(false);
    }

    [Then(@"^""([^""]*)"" is the models chosen$")]
    public async Task ModelsChosen(string name)
    {
        var chosen = world.Page.Locator(".settings .radio[aria-current='true']");
        await Expect(chosen).ToHaveCountAsync(1).ConfigureAwait(false);
        await Expect(chosen.Locator("strong")).ToContainTextAsync(name).ConfigureAwait(false);
    }

    [Then(@"^the settings show ""([^""]*)""$")]
    public Task SettingsShow(string heading) => Expect(world.Page.Locator(".settings").GetByRole(AriaRole.Heading, new() { Name = heading, Exact = true })).ToBeVisibleAsync();

    private ILocator DecisionRow(string decision, string title) =>
        world.Page.GetByRole(AriaRole.Table, new() { Name = "Decisions" }).Locator("[role=row]")
            .Filter(new() { Has = world.Page.Locator(".item-text", new() { HasTextString = decision }) })
            .Filter(new() { Has = world.Page.Locator(".cell-from", new() { HasTextString = title }) });
}
