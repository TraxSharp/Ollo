using System.Globalization;
using System.Text.Json;
using Ollo.PageTests.Support;
using Ollo.Summaries;

namespace Ollo.PageTests.Steps;

/// <summary>
/// Where Ada starts: in a browser or in the Mac app, and the meetings and projects she already has, made on the host as
/// the sync job and the page make them.
/// </summary>
[Binding]
public sealed class LibrarySteps(PageWorld world)
{
    [Given(@"^\w+ uses Ollo in a browser$")]
    public void InABrowser() => world.InApp = false;

    [Given(@"^\w+ uses Ollo in the Mac app$")]
    public async Task InTheMacApp()
    {
        world.InApp = true;
        await world.Context.AddInitScriptAsync(StandIns.MacApp(PageHost.UserKey)).ConfigureAwait(false);
    }

    [Given(@"^\w+ has a project ""([^""]*)""$")]
    public async Task AProject(string name) => world.Projects[name] = await world.Library.Project(name).ConfigureAwait(false);

    [Given(@"^\w+ has a meeting ""([^""]*)""$")]
    public Task AMeeting(string title) => Summarized(title, project: null, type: null);

    [Given(@"^\w+ has a meeting ""([^""]*)"" summarized as an? (.+)$")]
    public Task ATypedMeeting(string title, string type) =>
        Summarized(title, project: null, type: MeetingTypes.BuiltIn.Single(t => string.Equals(t.Name, type, StringComparison.Ordinal)).Key);

    [Given(@"^\w+ has a meeting ""([^""]*)"" in ""([^""]*)""$")]
    public Task AFiledMeeting(string title, string project) => Summarized(title, project, type: null);

    [Given(@"^\w+ has a meeting ""([^""]*)"" that is still uploading$")]
    public async Task AnUploadingMeeting(string title) => world.Meetings[title] = await world.Library.Announced(title, title + ".m4a").ConfigureAwait(false);

    [Given(@"^\w+ has a meeting ""([^""]*)"" with long notes$")]
    public Task ALongMeeting(string title) =>
        Summarized(title, project: null, type: null, Notes(Enumerable.Range(1, 30).Select(i => $"Decision {i.ToString(CultureInfo.InvariantCulture)}: we keep the long-standing plan for the quarter as written"), 1));

    [Given(@"^\w+ has a meeting ""([^""]*)"" with (\d+) action items$")]
    public Task ABusyMeeting(string title, int count) => Summarized(title, project: null, type: null, Notes(["Ship it"], count));

    [Given(@"^\w+ has named ""([^""]*)"" ""([^""]*)"" in ""([^""]*)""$")]
    public Task ANamedSpeaker(string label, string name, string title) => world.Library.NameSpeaker(world.Meetings[title], label, name);

    [Given(@"^\w+ has a word correction from ""([^""]*)"" to ""([^""]*)""$")]
    public Task ACorrection(string from, string to) => world.Library.Correct(from, to);

    /// <summary>A transcribed meeting with this title, summarized as its type (with the model's answer, if given).</summary>
    private async Task Summarized(string title, string? project, string? type, string? answer = null)
    {
        var library = world.Library;
        var sha = await library.Transcribed(title).ConfigureAwait(false);
        await library.Edit(sha, title, project is null ? null : world.Projects[project]).ConfigureAwait(false);
        if (type is not null)
            await library.Type(sha, type).ConfigureAwait(false);
        world.Host.Model.Answer = answer;
        try
        {
            await library.Summarized(sha).ConfigureAwait(false);
        }
        finally
        {
            world.Host.Model.Answer = null;
        }
        world.Meetings[title] = sha;
    }

    /// <summary>The model's notes, as the fake model answers them, with these decisions and this many action items.</summary>
    private static string Notes(IEnumerable<string> decisions, int actions) =>
        JsonSerializer.Serialize(new
        {
            title = "Fake meeting title",
            gist = "Notes 1",
            summary = "They talked.",
            decisions = decisions.Select(text => new { text, turns = new[] { 1 } }),
            actionItems = Enumerable.Range(1, actions).Select(i => new { owner = "You", task = actions == 1 ? "Send the notes" : $"Task {i.ToString(CultureInfo.InvariantCulture)}", turns = new[] { 1 } }),
            questions = Array.Empty<string>(),
            tags = Array.Empty<string>(),
            misheard = Array.Empty<object>(),
        });
}
