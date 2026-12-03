using System.Net.Http.Json;
using System.Text.Json;
using static Microsoft.Playwright.Assertions;

namespace Ollo.PageTests.Support;

/// <summary>What several steps do with the page: open it signed in, open a meeting, find its parts, read the bridge.</summary>
public static class Moves
{
    /// <summary>Long enough for a summary the model makes again, or a recording to be uploaded and transcribed.</summary>
    public const float Slow = 90_000;

    /// <summary>
    /// Opens the page signed in. In a browser, the way "Open in Browser" from the Mac app does it: a one-time code from
    /// POST /key-handoff (with the user key) in the address's #fragment, which the page swaps for the key. In the Mac app
    /// the key is already in window.olloApp (StandIns.MacApp).
    /// </summary>
    public static async Task Open(PageWorld world)
    {
        var page = await world.Context.NewPageAsync().ConfigureAwait(false);
        page.Console += (_, m) =>
        {
            if (string.Equals(m.Type, "error", StringComparison.Ordinal))
                world.Console.Add(m.Text);
        };
        page.PageError += (_, e) => world.Console.Add(e);
        world.Page = page;
        var path = "/";
        if (!world.InApp)
        {
            using var client = world.Host.Client();
            using var minted = await client.PostAsync(new Uri("key-handoff", UriKind.Relative), content: null).ConfigureAwait(false);
            var code = (await minted.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("code").GetString();
            path = "/#handoff=" + code;
        }
        await page.GotoAsync(path).ConfigureAwait(false);
        await Expect(Views(page)).ToBeVisibleAsync().ConfigureAwait(false);
    }

    public static ILocator Views(IPage page) => page.GetByRole(AriaRole.Navigation, new() { Name = "Views" });

    /// <summary>A view in the sidebar (Home, Meetings, Action items…), by its name; a count may follow it.</summary>
    public static ILocator View(IPage page, string name) =>
        Views(page).GetByRole(AriaRole.Button, new() { NameRegex = new System.Text.RegularExpressions.Regex("^" + System.Text.RegularExpressions.Regex.Escape(name) + @"(?:\s*\d+)?$", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(1)) });

    /// <summary>Goes to a view from the sidebar.</summary>
    public static Task GoTo(IPage page, string name) => View(page, name).ClickAsync();

    /// <summary>Opens the meeting from the Meetings view's timeline, opening the page first if need be.</summary>
    public static async Task OpenMeeting(PageWorld world, string title)
    {
        if (!world.HasPage)
            await Open(world).ConfigureAwait(false);
        var page = world.Page;
        await GoTo(page, "Meetings").ConfigureAwait(false);
        await page.GetByRole(AriaRole.Tablist, new() { Name = "Show meetings as" }).GetByRole(AriaRole.Tab, new() { Name = "Timeline", Exact = true }).ClickAsync().ConfigureAwait(false);
        await Card(page, title).ClickAsync().ConfigureAwait(false);
        await Expect(Panel(page).Locator(".print-head h1")).ToHaveTextAsync(title).ConfigureAwait(false);
    }

    public static ILocator Card(IPage page, string title) =>
        page.Locator("button.card").Filter(new() { Has = page.Locator(".card-title").GetByText(title, new() { Exact = true }) });

    /// <summary>The open meeting: its header, its tabs and their body, and its Details.</summary>
    public static ILocator Panel(IPage page) => page.Locator("article.meeting");

    /// <summary>The open meeting's Details, on its right.</summary>
    public static ILocator Details(IPage page) => Panel(page).GetByRole(AriaRole.Complementary, new() { Name = "Details" });

    public static ILocator Summary(IPage page) => page.Locator("section.summary");

    /// <summary>What the page says it did, in a status line (the meeting's, the Action items view's).</summary>
    public static ILocator Said(IPage page, string text) => page.GetByRole(AriaRole.Status).Filter(new() { HasText = text });

    /// <summary>
    /// Waits for the next message of this kind (its one key: share, reminders, calendarNow…) the page sent the Mac app
    /// after the ones already read, and returns its body.
    /// </summary>
    public static async Task<JsonElement> NextMessage(PageWorld world, string kind)
    {
        var read = world.Read.TryGetValue(kind, out var n) ? n : 0;
        var since = TimeProvider.System.GetTimestamp();
        while (true)
        {
            var posted = await world.Page.EvaluateAsync<JsonElement>("k => window.olloScenario.posted.filter(m => m && k in m).map(m => m[k])", kind).ConfigureAwait(false);
            if (posted.GetArrayLength() > read)
            {
                world.Read[kind] = read + 1;
                world.Messages[kind] = posted[read].Clone();
                return world.Messages[kind];
            }
            Assert.That(TimeProvider.System.GetElapsedTime(since), Is.LessThan(TimeSpan.FromSeconds(15)), $"the page didn't ask the Mac app for {kind}");
            await Task.Delay(100).ConfigureAwait(false);
        }
    }

    /// <summary>The links to other apps the page asked the browser to open (StandIns.Browser), in order.</summary>
    public static async Task<string[]> Opened(IPage page) =>
        await page.EvaluateAsync<string[]>("() => [...window.olloScenario.opened]").ConfigureAwait(false);

    /// <summary>Waits for the page to ask the browser to open a link to another app, and keeps it.</summary>
    public static async Task<string> NextLink(PageWorld world)
    {
        await world.Page.WaitForFunctionAsync("() => window.olloScenario.opened.length > 0").ConfigureAwait(false);
        world.Link = (await Opened(world.Page).ConfigureAwait(false))[^1];
        return world.Link;
    }
}
