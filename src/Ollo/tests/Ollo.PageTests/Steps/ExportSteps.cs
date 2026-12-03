using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Ollo.PageTests.Support;
using static Microsoft.Playwright.Assertions;

namespace Ollo.PageTests.Steps;

/// <summary>The meeting's Export menu, and the files it saves.</summary>
[Binding]
public sealed partial class ExportSteps(PageWorld world)
{
    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    [When(@"^\w+ opens the Export menu$")]
    public Task OpenTheMenu() => world.Page.GetByRole(AriaRole.Button, new() { Name = "Export ▾" }).ClickAsync();

    [When(@"^\w+ exports it as ""([^""]*)""$")]
    public async Task ExportAs(string format)
    {
        var page = world.Page;
        if (format.StartsWith("PDF", StringComparison.Ordinal))
        {
            await OpenTheMenu().ConfigureAwait(false);
            await page.GetByRole(AriaRole.Menuitem, new() { Name = format }).ClickAsync().ConfigureAwait(false);
            return;
        }
        var download = await page.RunAndWaitForDownloadAsync(async () =>
        {
            await OpenTheMenu().ConfigureAwait(false);
            await page.GetByRole(AriaRole.Menuitem, new() { Name = format }).ClickAsync().ConfigureAwait(false);
        }).ConfigureAwait(false);
        var path = await download.PathAsync().ConfigureAwait(false);
        world.Download = (download.SuggestedFilename, await File.ReadAllBytesAsync(path).ConfigureAwait(false));
    }

    [Then(@"^""([^""]*)"" can be chosen$")]
    public Task CanBeChosen(string format) => Expect(world.Page.GetByRole(AriaRole.Menuitem, new() { Name = format })).ToBeEnabledAsync();

    [Then(@"^""([^""]*)"" can't be chosen yet$")]
    public Task CannotBeChosen(string format) => Expect(world.Page.GetByRole(AriaRole.Menuitem, new() { Name = format })).ToBeDisabledAsync();

    /// <summary>"2026-12-02 Team standup.md": the day it was recorded, then the title.</summary>
    [Then(@"^\w+ gets the file ""([^""]*)""$")]
    public void GetsTheFile(string name) =>
        Assert.That(Downloaded().Name, Does.Match(@"^\d{4}-\d{2}-\d{2} " + Regex.Escape(name) + "$"));

    [Then(@"^the file has ""([^""]*)""$")]
    public void FileHas(string text) => Assert.That(Text(), Does.Contain(text));

    [Then(@"^the file does not have ""([^""]*)""$")]
    public void FileHasNot(string text) => Assert.That(Text(), Does.Not.Contain(text));

    [Then(@"^the file starts with ""([^""]*)""$")]
    public void FileStartsWith(string text) => Assert.That(Text(), Does.StartWith(text + "\n"));

    [Then(@"^the file has a line ""([^""]*)""$")]
    public void FileHasALine(string line) => Assert.That(Text().Split('\n'), Does.Contain(line));

    /// <summary>Every "start --> end" line in the file has the example's shape, digit for digit.</summary>
    [Then(@"^every cue is timed as ""([^""]*)""$")]
    public void EveryCueIsTimed(string example)
    {
        var shape = new Regex("^" + Digit.Replace(Regex.Escape(example), @"\d") + "$", RegexOptions.None, TimeSpan.FromSeconds(1));
        var times = Text().Split('\n').Where(l => l.Contains("-->", StringComparison.Ordinal)).ToList();
        Assert.That(times, Is.Not.Empty);
        Assert.That(times, Has.All.Matches(shape));
        Assert.That(times[0], Does.StartWith(example[..12]), "the first cue starts with the recording");
    }

    [Then(@"^every part of the Word file is well-formed XML$")]
    public void WordIsWellFormed()
    {
        using var zip = new ZipArchive(new MemoryStream(Downloaded().Bytes));
        Assert.That(zip.Entries.Select(e => e.FullName), Does.Contain("word/document.xml").And.Contain("[Content_Types].xml"));
        foreach (var entry in zip.Entries)
        {
            using var stream = entry.Open();
            Assert.DoesNotThrow(() => XDocument.Load(stream), entry.FullName);
        }
    }

    /// <summary>The document's text: each paragraph's runs joined, a line per paragraph.</summary>
    [Then(@"^the Word document has ""([^""]*)""$")]
    public void WordHas(string text)
    {
        using var zip = new ZipArchive(new MemoryStream(Downloaded().Bytes));
        using var stream = (zip.GetEntry("word/document.xml") ?? throw new AssertionException("The Word file has no word/document.xml.")).Open();
        var paragraphs = XDocument.Load(stream).Descendants(W + "p").Select(p => string.Concat(p.Descendants(W + "t").Select(t => t.Value)));
        Assert.That(string.Join('\n', paragraphs), Does.Contain(text));
    }

    [Then(@"^the browser's print dialog opens$")]
    public Task PrintDialogOpens() => world.Page.WaitForFunctionAsync("() => window.olloScenario.printed.length > 0");

    [Then(@"^the browser's print dialog doesn't open$")]
    public async Task NoPrintDialog() => Assert.That(await world.Page.EvaluateAsync<int>("() => window.olloScenario.printed.length").ConfigureAwait(false), Is.Zero);

    [Then(@"^the Mac app is asked to print ""([^""]*)""$")]
    public async Task AskedToPrint(string title) =>
        Assert.That((await Moves.NextMessage(world, "print").ConfigureAwait(false)).GetProperty("title").GetString(), Is.EqualTo(title));

    [When(@"^the page is printed$")]
    public Task Printed() => world.Page.EmulateMediaAsync(new() { Media = Media.Print });

    [Then(@"^the printed page shows the heading ""([^""]*)""$")]
    public Task PrintShowsHeading(string title) => Expect(Moves.Panel(world.Page).Locator(".print-head h1")).ToHaveTextAsync(title);

    [Then(@"^the printed page shows the summary$")]
    public Task PrintShowsSummary() => Expect(Moves.Summary(world.Page)).ToBeVisibleAsync();

    [Then(@"^the printed page hides the meeting's buttons$")]
    public async Task PrintHidesButtons()
    {
        var panel = Moves.Panel(world.Page);
        await Expect(panel.GetByRole(AriaRole.Button, new() { Name = "Export ▾" })).ToBeHiddenAsync().ConfigureAwait(false);
        await Expect(panel.GetByRole(AriaRole.Button, new() { Name = "Copy summary" })).ToBeHiddenAsync().ConfigureAwait(false);
        await Expect(panel.Locator(".meeting-form")).ToBeHiddenAsync().ConfigureAwait(false);
        await Expect(Moves.Details(world.Page)).ToBeHiddenAsync().ConfigureAwait(false);
    }

    [Then(@"^the printed page hides the sidebar$")]
    public Task PrintHidesSidebar() => Expect(world.Page.Locator("nav.sidebar")).ToBeHiddenAsync();

    [Then(@"^the page prints as a PDF$")]
    public async Task PrintsAsPdf()
    {
        var pdf = await world.Page.PdfAsync(new() { Format = "A4" }).ConfigureAwait(false);
        Assert.That(Encoding.ASCII.GetString(pdf, 0, 5), Is.EqualTo("%PDF-"));
    }

    private (string Name, byte[] Bytes) Downloaded() => world.Download ?? throw new InvalidOperationException("Nothing was exported.");

    private string Text() => Encoding.UTF8.GetString(Downloaded().Bytes).Replace("\r\n", "\n", StringComparison.Ordinal);

    [GeneratedRegex(@"\d", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Digit { get; }
}
