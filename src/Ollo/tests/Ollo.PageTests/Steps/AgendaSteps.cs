using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Ollo.Live;
using Ollo.PageTests.Support;
using static Microsoft.Playwright.Assertions;

namespace Ollo.PageTests.Steps;

/// <summary>
/// The live agenda while Ada records. What is said goes straight into the live session (<see cref="LiveSession.Heard"/>),
/// as the decoder would put it there, and the stand-in decision model answers each live question by the words of the
/// lines it is about, so a scenario says what happens in plain words.
/// </summary>
[Binding]
public sealed partial class AgendaSteps(PageWorld world)
{
    private IPage? _panel;
    private double _clock = 5;

    private IPage Panel => _panel ?? throw new InvalidOperationException("Ada hasn't opened the live panel.");

    private static ILocator Agenda(IPage page) => page.Locator("[aria-label='Live agenda']");

    private static ILocator Item(IPage page, string group, string text) =>
        Agenda(page).Locator($"section.agenda-group[aria-label='{group}'] li[data-item]").Filter(new() { HasText = text });

    /// <summary>
    /// "?" raises a question, "decided" settles something, "I'll" takes a task on, "last time" refers to an earlier
    /// meeting; "answer" answers a question, "done" ticks a Brief item, "blocked" is something for Blockers. Nothing
    /// reverses an earlier decision. The model is checked, so the live ticks run.
    /// </summary>
    [Given(@"^the decision model goes by what is said$")]
    public async Task ByWhatIsSaid()
    {
        world.Host.Model.DecideWith = Answer;
        await world.Library.CheckTheModel().ConfigureAwait(false);
    }

    [Given(@"^the model's recap is ""([^""]*)""$")]
    public void Recap(string recap) => world.Host.Model.Recap = recap;

    [When(@"^the call says ""([^""]*)""$")]
    public Task CallSays(string text) => Say("Call", text);

    [When(@"^\w+ says ""([^""]*)""$")]
    public Task YouSay(string text) => Say("You", text);

    [When(@"^\w+ picks the Brief for ""([^""]*)""$")]
    public Task PickBrief(string project) =>
        world.Page.Locator("section.live").GetByLabel("Project").SelectOptionAsync(world.Projects[project]);

    [When(@"^\w+ picks the meeting type ""([^""]*)""$")]
    public Task PickType(string type) =>
        world.Page.Locator("section.live").GetByLabel("Meeting type").SelectOptionAsync(new SelectOptionValue { Label = type });

    [Then(@"^the agenda's open questions include ""([^""]*)""$")]
    public async Task OpenQuestion(string text)
    {
        var item = Item(world.Page, "Questions", text);
        await Expect(item).ToBeVisibleAsync(new() { Timeout = Moves.Slow }).ConfigureAwait(false);
        await Expect(item).ToHaveClassAsync(Open).ConfigureAwait(false);
    }

    [Then(@"^""([^""]*)"" is not discussed yet$")]
    public Task NotDiscussed(string text) => Expect(Item(world.Page, "Not discussed yet", text)).ToBeVisibleAsync();

    [Then(@"^the question ""([^""]*)"" is answered$")]
    public async Task Answered(string text)
    {
        var item = Item(world.Page, "Questions", text);
        await Expect(item).ToHaveClassAsync(AnsweredClass, new() { Timeout = Moves.Slow }).ConfigureAwait(false);
        await Expect(item).ToContainTextAsync("answered").ConfigureAwait(false);
    }

    [Then(@"^nothing is left not discussed yet$")]
    public Task NothingLeft() => Expect(Agenda(world.Page).Locator("section.agenda-group[aria-label='Not discussed yet']")).ToHaveCountAsync(0);

    [Then(@"^the Brief item ""([^""]*)"" is open$")]
    public async Task BriefOpen(string text)
    {
        var item = Item(world.Page, "Brief", text);
        await Expect(item).ToBeVisibleAsync(new() { Timeout = Moves.Slow }).ConfigureAwait(false);
        await Expect(item).ToHaveClassAsync(Open).ConfigureAwait(false);
    }

    [Then(@"^the Brief item ""([^""]*)"" is done$")]
    public async Task BriefDone(string text)
    {
        var item = Item(world.Page, "Brief", text);
        await Expect(item).ToHaveClassAsync(DoneClass, new() { Timeout = Moves.Slow }).ConfigureAwait(false);
        await Expect(item).ToContainTextAsync("☑").ConfigureAwait(false);
    }

    [Then(@"^the agenda's ""([^""]*)"" section has ""([^""]*)""$")]
    public Task SectionHas(string section, string text) => Expect(Item(world.Page, section, text)).ToBeVisibleAsync(new() { Timeout = Moves.Slow });

    [Then(@"^a card from ""([^""]*)"" says ""([^""]*)""$")]
    public async Task Card(string meeting, string text)
    {
        var card = Item(world.Page, "From earlier meetings", text);
        await Expect(card).ToBeVisibleAsync(new() { Timeout = Moves.Slow }).ConfigureAwait(false);
        await Expect(card.GetByRole(AriaRole.Link)).ToContainTextAsync(meeting).ConfigureAwait(false);
    }

    [When(@"^\w+ dismisses ""([^""]*)"" with the keyboard$")]
    public async Task Dismiss(string text)
    {
        var item = Item(world.Page, "Questions", text);
        await item.FocusAsync().ConfigureAwait(false);
        await item.PressAsync("n").ConfigureAwait(false);
    }

    [Then(@"^the agenda no longer shows ""([^""]*)""$")]
    public Task Gone(string text) => Expect(Agenda(world.Page).Locator("li[data-item]").Filter(new() { HasText = text })).ToHaveCountAsync(0);

    [When(@"^\w+ opens the live panel$")]
    public async Task OpenPanel()
    {
        _panel = await world.Context.NewPageAsync().ConfigureAwait(false);
        _panel.PageError += (_, e) => world.Console.Add(e);
        // Signed in as the main window is: the key from the Mac app, or a one-time code in a browser.
        var path = "/?view=live-panel";
        if (!world.InApp)
        {
            using var client = world.Host.Client();
            using var minted = await client.PostAsync(new Uri("key-handoff", UriKind.Relative), content: null).ConfigureAwait(false);
            path += "#handoff=" + (await minted.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("code").GetString();
        }
        await _panel.GotoAsync(path).ConfigureAwait(false);
    }

    [Then(@"^the live panel is waiting for a recording$")]
    public async Task PanelWaits()
    {
        await Expect(Panel.Locator(".agenda-panel-head")).ToContainTextAsync("Waiting for a recording").ConfigureAwait(false);
        await Expect(Panel.GetByRole(AriaRole.Navigation, new() { Name = "Views" })).ToHaveCountAsync(0).ConfigureAwait(false);
    }

    [Then(@"^the live panel shows the open question ""([^""]*)""$")]
    public async Task PanelShows(string text)
    {
        await Expect(Item(Panel, "Questions", text)).ToBeVisibleAsync(new() { Timeout = Moves.Slow }).ConfigureAwait(false);
        await Expect(Panel.Locator(".agenda-panel-head")).ToContainTextAsync("Live").ConfigureAwait(false);
    }

    [When(@"^\w+ asks to be caught up$")]
    public async Task CatchUp()
    {
        var button = world.Page.Locator("section.live").GetByRole(AriaRole.Button, new() { Name = "Catch me up", Exact = true });
        await Expect(button).ToBeVisibleAsync(new() { Timeout = Moves.Slow }).ConfigureAwait(false);
        await button.ClickAsync().ConfigureAwait(false);
    }

    [Then(@"^the catch-up says ""([^""]*)""$")]
    public Task CatchUpSays(string text) => Expect(world.Page.Locator(".agenda-recap")).ToContainTextAsync(text, new() { Timeout = Moves.Slow });

    /// <summary>Each sentence a line of its own, three seconds apart, in the recording under way.</summary>
    private async Task Say(string speaker, string text)
    {
        var session = await Session().ConfigureAwait(false);
        foreach (var sentence in Sentences.Split(text).Where(s => s.Length > 0))
        {
            session.Heard(speaker, _clock, _clock + 2.5, sentence.Trim());
            _clock += 3;
        }
    }

    /// <summary>The live session of Ada's recording, once the page has opened it.</summary>
    private async Task<LiveSession> Session()
    {
        var sessions = world.Host.Services.GetRequiredService<LiveSessions>();
        for (var i = 0; i < 60; i++)
        {
            if (sessions.All.FirstOrDefault(s => !s.Ended) is { } session)
            {
                _clock = Math.Max(_clock, session.Since(0).Select(l => l.End).DefaultIfEmpty(0).Max() + 1);
                return session;
            }
            await Task.Delay(TimeSpan.FromMilliseconds(250), TimeProvider.System).ConfigureAwait(false);
        }
        throw new AssertionException("The page didn't open a live session.");
    }

    private static JsonObject? Answer(string state, string key, JsonObject question)
    {
        JsonObject? data;
        try
        {
            data = JsonNode.Parse(state) as JsonObject;
        }
        catch (JsonException)
        {
            data = null;
        }
        // The state as sent (camelCase); the whole of it when it isn't one object.
        string Field(string name) =>
            data is null ? state : data.FirstOrDefault(p => string.Equals(p.Key, name, StringComparison.OrdinalIgnoreCase)).Value?.ToString() ?? "";
        var last = Field("LastLines");
        return key switch
        {
            "DecisionSettled" => YesNo(last.Contains("decided", StringComparison.OrdinalIgnoreCase)),
            "ActionAgreed" => YesNo(last.Contains("I'll", StringComparison.OrdinalIgnoreCase)),
            "QuestionOpen" => YesNo(last.Contains('?', StringComparison.Ordinal)),
            "RefersToEarlier" => YesNo(last.Contains("last time", StringComparison.OrdinalIgnoreCase)),
            "SaysForSection" => YesNo(string.Equals(Field("Section"), "Blockers", StringComparison.Ordinal) && last.Contains("blocked", StringComparison.OrdinalIgnoreCase)),
            "Reverses" => YesNo(yes: false),
            "QuestionFate" => Choice(Field("NewestLines").Contains("answer", StringComparison.OrdinalIgnoreCase) ? "Answered" : "StillOpen"),
            "ItemStatus" => Choice(Field("Excerpt").Contains("done", StringComparison.OrdinalIgnoreCase) ? "Done" : "NotMentioned"),
            _ => null,
        };
    }

    private static JsonObject YesNo(bool yes) => new() { ["type"] = "noul", ["noul"] = yes ? 0.95 : 0.05 };

    private static JsonObject Choice(string choice) => new() { ["type"] = "choice", ["choice"] = choice, ["confidence"] = 0.95 };

    [GeneratedRegex(@"(?<=[.?!])\s+", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Sentences { get; }

    [GeneratedRegex(@"\bopen\b", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Open { get; }

    [GeneratedRegex(@"\banswered\b", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex AnsweredClass { get; }

    [GeneratedRegex(@"\bdone\b", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex DoneClass { get; }

}
