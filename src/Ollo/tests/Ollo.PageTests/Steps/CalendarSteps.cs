using System.Globalization;
using Ollo.PageTests.Support;
using static Microsoft.Playwright.Assertions;

namespace Ollo.PageTests.Steps;

/// <summary>
/// Recording in the Mac app with the calendar on: the page asks the app for the meeting happening now, and the steps
/// answer as the app does (mac/Sources/Ollo/MainWindow.swift, sendCalendarNow), by calling window.olloCalendarNow with
/// the event CalendarChoice.swift makes. Chromium's fake microphone is what's recorded.
/// </summary>
[Binding]
public sealed class CalendarSteps(PageWorld world)
{
    [When(@"^\w+ starts recording$")]
    public async Task StartRecording()
    {
        var page = world.Page;
        await page.Locator("button.rec-start").ClickAsync().ConfigureAwait(false);
        await Expect(page.Locator("button.rec-stop")).ToBeVisibleAsync().ConfigureAwait(false);
        world.RecordingSince = TimeProvider.System.GetTimestamp();
    }

    /// <summary>Stops once the recording holds a couple of seconds of sound.</summary>
    [When(@"^\w+ stops recording$")]
    public async Task StopRecording()
    {
        var left = TimeSpan.FromSeconds(2) - TimeProvider.System.GetElapsedTime(world.RecordingSince);
        if (left > TimeSpan.Zero)
            await Task.Delay(left, TimeProvider.System).ConfigureAwait(false);
        await world.Page.Locator("button.rec-stop").ClickAsync().ConfigureAwait(false);
        await Expect(world.Page.Locator("button.rec-start")).ToBeVisibleAsync().ConfigureAwait(false);
    }

    [Then(@"^the Mac app is asked for the meeting happening now$")]
    public async Task AskedForTheEvent() => Assert.That((await Moves.NextMessage(world, "calendarNow").ConfigureAwait(false)).GetBoolean(), Is.True);

    [When(@"^the Mac app answers that the meeting now is ""([^""]*)"" with$")]
    public Task AnswerWithPeople(string title, DataTable people) =>
        Answer(title, people.Rows.Select(r => new { name = r["name"], email = r["email"] }).ToArray());

    [When(@"^the Mac app answers that the meeting now is ""([^""]*)"" with no one else$")]
    public Task AnswerAlone(string title) => Answer(title, []);

    [Then(@"^the Brief says ""([^""]*)""$")]
    public Task BriefSays(string text) => Expect(world.Page.Locator("section.live .live-calendar")).ToHaveTextAsync(text);

    [Then(@"^the Brief is for ""([^""]*)""$")]
    public Task BriefIsFor(string project) => Expect(world.Page.Locator("section.live").GetByLabel("Project")).ToHaveValueAsync(world.Projects[project]);

    /// <summary>Once the recording is uploaded and transcribed, the meeting takes the event's title by itself.</summary>
    [Then(@"^the meeting ""([^""]*)"" is on \w+'s timeline$")]
    public async Task OnTheTimeline(string title)
    {
        await Moves.GoTo(world.Page, "Meetings").ConfigureAwait(false);
        await Expect(Moves.Card(world.Page, title)).ToBeVisibleAsync(new() { Timeout = Moves.Slow }).ConfigureAwait(false);
    }

    /// <summary>From the meeting's Details: the transcript shows, with a name to give each speaker.</summary>
    [When(@"^\w+ starts naming the speakers$")]
    public async Task NameSpeakers()
    {
        await Moves.Details(world.Page).GetByRole(AriaRole.Button, new() { Name = "Name speakers", Exact = true }).ClickAsync(new() { Timeout = Moves.Slow }).ConfigureAwait(false);
        await Expect(world.Page.Locator("section.transcript .speaker-names")).ToBeVisibleAsync(new() { Timeout = Moves.Slow }).ConfigureAwait(false);
    }

    [Then(@"^the names offered from the calendar are ""([^""]*)""$")]
    public Task NamesOffered(string names) => Expect(world.Page.Locator(".speaker-choices button")).ToHaveTextAsync(names.Split(", "));

    [When(@"^\w+ picks ""([^""]*)"" from the calendar$")]
    public Task Pick(string name) => world.Page.Locator(".speaker-choices").GetByRole(AriaRole.Button, new() { Name = name, Exact = true }).ClickAsync();

    [Then(@"^the first speaker is named ""([^""]*)""$")]
    public Task FirstSpeaker(string name) => Expect(world.Page.Locator(".speaker-names input").First).ToHaveValueAsync(name);

    /// <summary>The event as the Mac app sends it: started a few minutes ago, an hour long, on the Work calendar.</summary>
    private async Task Answer(string title, object[] attendees)
    {
        var now = TimeProvider.System.GetUtcNow();
        var calendar = new { title, start = now.AddMinutes(-3).ToString("O", CultureInfo.InvariantCulture), end = now.AddMinutes(57).ToString("O", CultureInfo.InvariantCulture), attendees, calendar = "Work" };
        await world.Page.EvaluateAsync("e => window.olloCalendarNow && window.olloCalendarNow(e)", calendar).ConfigureAwait(false);
    }
}
