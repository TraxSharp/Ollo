using System.Text.RegularExpressions;

namespace Ollo.PageTests.Support;

/// <summary>
/// One Chromium for the run, launched with a fake microphone that is always allowed; for each scenario a host of its own
/// and a fresh browser context, traced. A failed scenario leaves its trace, a screenshot and the page's console errors in
/// OLLO_PAGE_RESULTS (TestResults/page by default); open the trace with Playwright's trace viewer.
/// </summary>
[Binding]
public sealed partial class Hooks(PageWorld world, ScenarioContext scenario)
{
    private static IPlaywright? s_playwright;
    private static IBrowser? s_browser;

    private static IBrowser Browser => s_browser ?? throw new InvalidOperationException("Chromium hasn't started.");

    [BeforeTestRun]
    public static async Task Launch()
    {
        s_playwright = await Playwright.CreateAsync().ConfigureAwait(false);
        s_browser = await s_playwright.Chromium.LaunchAsync(new()
        {
            Headless = true,
            // Recording through the page: Chromium's own test microphone (a beep), allowed without asking.
            Args = ["--use-fake-device-for-media-stream", "--use-fake-ui-for-media-stream"],
        }).ConfigureAwait(false);
    }

    [AfterTestRun]
    public static async Task Close()
    {
        if (s_browser is not null)
            await s_browser.DisposeAsync().ConfigureAwait(false);
        s_playwright?.Dispose();
    }

    [BeforeScenario]
    public async Task Start()
    {
        // A scenario tagged @cloud runs with the opt-in cloud model on (a fake provider); every other one without.
        world.Host = PageHost.Start(cloud: scenario.ScenarioInfo.CombinedTags.Contains("cloud", StringComparer.Ordinal));
        var origin = world.Host.Address.GetLeftPart(UriPartial.Authority);
        world.Context = await Browser.NewContextAsync(new() { BaseURL = origin, AcceptDownloads = true, ViewportSize = new() { Width = 1400, Height = 900 } }).ConfigureAwait(false);
        await world.Context.GrantPermissionsAsync(["clipboard-read", "clipboard-write", "microphone"], new() { Origin = origin }).ConfigureAwait(false);
        await world.Context.AddInitScriptAsync(StandIns.Browser).ConfigureAwait(false);
        world.Context.SetDefaultTimeout(15_000);
        await world.Context.Tracing.StartAsync(new() { Screenshots = true, Snapshots = true, Sources = false }).ConfigureAwait(false);
    }

    [AfterScenario]
    public async Task Stop()
    {
        var failed = scenario.TestError is not null;
        var folder = Environment.GetEnvironmentVariable("OLLO_PAGE_RESULTS") is { Length: > 0 } set ? set : Path.Combine("TestResults", "page");
        var name = Unsafe.Replace(scenario.ScenarioInfo.Title, "-").Trim('-');
        if (failed)
        {
            Directory.CreateDirectory(folder);
            if (world.HasPage)
                await world.Page.ScreenshotAsync(new() { Path = Path.Combine(folder, name + ".png"), FullPage = true }).ConfigureAwait(false);
            await File.WriteAllLinesAsync(Path.Combine(folder, name + ".console.txt"), world.Console).ConfigureAwait(false);
        }
        await world.Context.Tracing.StopAsync(new() { Path = failed ? Path.Combine(folder, name + ".trace.zip") : null }).ConfigureAwait(false);
        await world.Context.DisposeAsync().ConfigureAwait(false);
        await world.Host.DisposeAsync().ConfigureAwait(false);
    }

    [GeneratedRegex("[^A-Za-z0-9]+", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Unsafe { get; }
}
