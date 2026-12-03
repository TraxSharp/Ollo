using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;

namespace Ollo.Tests.IntegrationTests;

/// <summary>
/// The opt-in cloud model end to end, against a fake provider: meetings outside Keep-local projects go to it (and say
/// so), Keep-local ones never do (summaries, checks, Ask, the live agenda), and its key never shows up anywhere.
/// </summary>
[TestFixture]
public class CloudModelTests
{
    private CloudHost? _host;

    [TearDown]
    public async ValueTask Stop()
    {
        if (_host is not null)
            await _host.DisposeAsync().ConfigureAwait(false);
        _host = null;
    }

    private CloudHost Start(bool anthropic = true, bool localEmbeddings = false) => _host = new CloudHost(anthropic, localEmbeddings);

    private CloudHost Host => _host ?? throw new InvalidOperationException("Not started.");

    [TestCase(true, "Claude", "claude-opus-5-5", "/v1/messages", TestName = "Anthropic: a meeting outside Keep-local projects is summarized by Claude, and says so")]
    [TestCase(false, "OpenAI", "gpt-6.2-sol", "/v1/chat/completions", TestName = "OpenAI: a meeting outside Keep-local projects is summarized by GPT, and says so")]
    public async Task AMeetingOutsideKeepLocal_IsSummarizedInTheCloud(bool anthropic, string provider, string model, string endpoint)
    {
        Start(anthropic);
        var sha = await Host.Transcribed("cloud one").ConfigureAwait(false);

        await Host.Summarized(sha).ConfigureAwait(false);

        var summary = await Host.Summary(sha).ConfigureAwait(false);
        Assert.That(summary.GetProperty("where").GetString(), Is.EqualTo("cloud"));
        Assert.That(summary.GetProperty("provider").GetString(), Is.EqualTo(provider));
        Assert.That(summary.GetProperty("model").GetString(), Is.EqualTo(model));
        Assert.That(Host.Cloud.Asked.Select(r => r.Url.AbsolutePath), Has.Some.EqualTo(endpoint));
        Assert.That(Host.Cloud.Asked.Select(r => r.Url.Host).Distinct(StringComparer.Ordinal), Is.EqualTo(new[] { anthropic ? "api.anthropic.com" : "api.openai.com" }));
        Assert.That(Host.Cloud.Model.Prompts.Single(), Does.Contain("Meeting: cloud one"));
        Assert.That(Host.Cloud.Model.ChatDecisions, Is.Not.Empty, "the checks went to the cloud's decision model too");
        Assert.That(Host.Local.Prompts, Is.Empty, "the local model wrote nothing");
        Assert.That(Host.Local.ChatDecisions, Is.Empty, "and answered no check");

        var models = (await Host.Timeline().ConfigureAwait(false)).GetProperty("models").EnumerateArray().ToList();
        var cloud = models.Single(m => m.GetProperty("cloud").GetBoolean() && string.Equals(m.GetProperty("role").GetString(), "summaries", StringComparison.Ordinal));
        Assert.That(cloud.GetProperty("provider").GetString(), Is.EqualTo(provider));
        Assert.That(cloud.GetProperty("connected").GetBoolean(), Is.True);
    }

    [Test]
    public async Task AKeepLocalMeeting_IsSummarizedAndChecked_OnlyByTheLocalModel()
    {
        Start();
        var project = await Host.Project("Private", keepLocal: true).ConfigureAwait(false);
        var sha = await Host.Transcribed("private one", project).ConfigureAwait(false);

        await Host.Summarized(sha).ConfigureAwait(false);

        var summary = await Host.Summary(sha).ConfigureAwait(false);
        Assert.That(summary.GetProperty("where").GetString(), Is.EqualTo("local"));
        Assert.That(summary.GetProperty("model").GetString(), Is.EqualTo("qwen3.6-35b-a3b"));
        Assert.That(Host.Local.Prompts.Single(), Does.Contain("Meeting: private one"));
        Assert.That(Host.Local.ChatDecisions, Is.Not.Empty, "the checks went to the local model");
        Assert.That(Host.Cloud.Asked, Is.Empty, "nothing of it reached the cloud");
    }

    [Test]
    public async Task AKeepLocalMeeting_WithNoLocalModel_Waits_AndIsNeverSentToTheCloud()
    {
        Start();
        var project = await Host.Project("Private", keepLocal: true).ConfigureAwait(false);
        Host.Local.Up = false;
        var sha = await Host.Transcribed("private waits", project).ConfigureAwait(false);

        for (var i = 0; i < 3; i++)
            await Host.Health().ConfigureAwait(false);

        Assert.That(await Host.StateOf(sha).ConfigureAwait(false), Is.EqualTo("Transcribed"));
        Assert.That((await Host.Do("summarizeMeeting", $"{{ sha256: \"{sha}\" }}", CloudHost.UserKey).ConfigureAwait(false)).Problem, Is.EqualTo("MODEL_UNAVAILABLE"));
        Assert.That((await Host.Ask("What happened?", project).ConfigureAwait(false)).GetProperty("problem").GetString(), Is.EqualTo("LOCAL_ONLY_UNAVAILABLE"));
        Assert.That(Host.Cloud.Asked, Is.Empty);

        Host.Local.Up = true;
        await Host.Summarized(sha).ConfigureAwait(false);
        Assert.That(Host.Cloud.Asked, Is.Empty, "summarized locally once the local model was back");
    }

    [Test]
    public async Task TurningKeepLocalOn_KeepsTheNextSummaryLocal()
    {
        Start();
        var project = await Host.Project("Later private", keepLocal: false).ConfigureAwait(false);
        var sha = await Host.Transcribed("later private", project).ConfigureAwait(false);
        await Host.Summarized(sha).ConfigureAwait(false);
        Assert.That((await Host.Summary(sha).ConfigureAwait(false)).GetProperty("where").GetString(), Is.EqualTo("cloud"));
        var asked = Host.Cloud.Asked.Count;

        Assert.That((await Host.Do("setKeepLocal", $"{{ key: \"{project}\", keepLocal: true }}", CloudHost.UserKey).ConfigureAwait(false)).Problem, Is.Null);
        var keep = (await Host.Timeline().ConfigureAwait(false)).GetProperty("projects").EnumerateArray().Single(p => string.Equals(p.GetProperty("key").GetString(), project, StringComparison.Ordinal));
        Assert.That(keep.GetProperty("keepLocal").GetBoolean(), Is.True);
        Assert.That((await Host.Do("summarizeMeeting", $"{{ sha256: \"{sha}\" }}", CloudHost.UserKey).ConfigureAwait(false)).Problem, Is.Null);
        await Host.Summarized(sha).ConfigureAwait(false);

        Assert.That((await Host.Summary(sha).ConfigureAwait(false)).GetProperty("where").GetString(), Is.EqualTo("local"));
        Assert.That(Host.Cloud.Asked, Has.Count.EqualTo(asked), "summarized again without the cloud");
    }

    [Test]
    public async Task AskAcrossProjects_LeavesKeepLocalMeetingsOutOfTheCloud_AndAskWithinOneUsesTheLocalModel()
    {
        Start();
        var project = await Host.Project("Private", keepLocal: true).ConfigureAwait(false);
        var open = await Host.Transcribed("open budget talk").ConfigureAwait(false);
        var kept = await Host.Transcribed("private budget talk", project).ConfigureAwait(false);
        await Host.Summarized(open).ConfigureAwait(false);
        await Host.Summarized(kept).ConfigureAwait(false);
        Host.Cloud.Model.Answer = """{ "answer": "From the cloud.", "sources": [1] }""";
        Host.Local.Answer = """{ "answer": "From here.", "sources": [1] }""";

        var across = await Host.Ask("What about the budget?").ConfigureAwait(false);

        Assert.That(across.GetProperty("answer").GetString(), Is.EqualTo("From the cloud."));
        Assert.That(across.GetProperty("where").GetString(), Is.EqualTo("cloud"));
        Assert.That(across.GetProperty("leftOut").GetInt32(), Is.EqualTo(1));
        var prompt = Host.Cloud.Model.Prompts.Last();
        Assert.That(prompt, Does.Contain("open budget talk"));
        Assert.That(string.Join('\n', Host.Cloud.Requests.Select(r => r.Body)), Does.Not.Contain("private budget talk"), "no request carried the Keep-local meeting");

        var within = await Host.Ask("What about the budget?", project).ConfigureAwait(false);

        Assert.That(within.GetProperty("answer").GetString(), Is.EqualTo("From here."));
        Assert.That(within.GetProperty("where").GetString(), Is.EqualTo("local"));
        Assert.That(Host.Local.Prompts.Last(), Does.Contain("private budget talk"));
    }

    [Test]
    public async Task WithCloudEmbeddings_OnlyMeetingsOutsideKeepLocalAreIndexed()
    {
        Start(anthropic: false);
        var project = await Host.Project("Private", keepLocal: true).ConfigureAwait(false);
        var open = await Host.Transcribed("open indexed").ConfigureAwait(false);
        var kept = await Host.Transcribed("private not indexed", project).ConfigureAwait(false);
        await Host.Summarized(open).ConfigureAwait(false);
        await Host.Summarized(kept).ConfigureAwait(false);
        await Host.Health().ConfigureAwait(false);

        var embedded = Host.Cloud.Requests.Where(r => r.Url.AbsolutePath.EndsWith("/embeddings", StringComparison.Ordinal)).Select(r => r.Body).ToList();
        Assert.That(embedded, Is.Not.Empty, "the open meeting was indexed by the cloud's embedding model");
        Assert.That(string.Join('\n', embedded), Does.Not.Contain("private not indexed"));
        Assert.That(string.Join('\n', Host.Cloud.Requests.Select(r => r.Body)), Does.Not.Contain("private not indexed"));
    }

    [Test]
    public async Task TheLiveAgenda_OfAKeepLocalRecording_NeverReachesTheCloud_AndAnOpenOneDoes()
    {
        Start();
        var project = await Host.Project("Private", keepLocal: true).ConfigureAwait(false);
        await Host.Health().ConfigureAwait(false);

        var kept = await Host.Record(project).ConfigureAwait(false);
        LiveSay(kept, "the private plan is secret", "we decided to ship the private plan", "what is the private budget?");
        await Until(() => !Host.Local.ChatDecisions.IsEmpty).ConfigureAwait(false);
        Assert.That(string.Join('\n', Host.Cloud.Requests.Select(r => r.Body)), Does.Not.Contain("private plan"), "the Keep-local recording stayed local");

        var open = await Host.Record(project: null).ConfigureAwait(false);
        LiveSay(open, "the open plan is fine", "we decided to ship the open plan", "what is the open budget?");
        await Until(() => Host.Cloud.Requests.Any(r => r.Body.Contains("open plan", StringComparison.Ordinal))).ConfigureAwait(false);
        Assert.That(string.Join('\n', Host.Cloud.Requests.Select(r => r.Body)), Does.Not.Contain("private plan"));
    }

    [Test]
    public async Task AKeepLocalProjectsTags_AreNeverSentToTheCloud_WithAnotherMeeting()
    {
        Start();
        var project = await Host.Project("Private", keepLocal: true).ConfigureAwait(false);
        Host.Local.Answer = Notes(tag: "acme takeover", task: "Send the notes");
        var kept = await Host.Transcribed("private tagged", project).ConfigureAwait(false);
        await Host.Summarized(kept).ConfigureAwait(false);
        await Host.Health().ConfigureAwait(false); // the summary's tags go on the meeting
        var alsoKept = await Host.Transcribed("private second", project).ConfigureAwait(false);
        await Host.Summarized(alsoKept).ConfigureAwait(false);
        Assert.That(Host.Local.Prompts.Last(), Does.Contain("acme-takeover"), "the local model is told the tags you use (stored as acme-takeover)");

        var open = await Host.Transcribed("open after").ConfigureAwait(false);
        await Host.Summarized(open).ConfigureAwait(false);

        Assert.That(Host.Cloud.Model.Prompts.Single(), Does.Contain("Meeting: open after"));
        Assert.That(string.Join('\n', Host.Cloud.Requests.Select(r => r.Body)), Does.Not.Contain("acme-takeover"), "a Keep-local meeting's tags stayed local");
    }

    [Test]
    public async Task RefilingARecording_OutOfAKeepLocalProject_NeverSendsThatProjectsBriefToTheCloud()
    {
        Start();
        var project = await Host.Project("Private", keepLocal: true).ConfigureAwait(false);
        Host.Local.Answer = Notes(tag: "private", task: "Wire the acme escrow");
        var earlier = await Host.Transcribed("private earlier", project).ConfigureAwait(false);
        await Host.Summarized(earlier).ConfigureAwait(false);
        await Host.Health().ConfigureAwait(false);

        var session = await Host.Record(project).ConfigureAwait(false);
        Assert.That(session.Agenda.Following(Ollo.Live.Agenda.AgendaKinds.Brief, _ => true).Select(e => e.Text), Does.Contain("Wire the acme escrow"), "the Brief showed");
        using (var client = Host.Client())
        using (var refiled = await client.PostAsJsonAsync($"/live/{session.Id}/agenda", new { projectKey = (string?)null }).ConfigureAwait(false))
            Assert.That((int)refiled.StatusCode, Is.EqualTo(200));
        LiveSay(session, "about the acme escrow wiring", "we decided the open plan", "is the escrow done?");
        await Until(() => Host.Cloud.Requests.Any(r => r.Body.Contains("open plan", StringComparison.Ordinal))).ConfigureAwait(false);
        await Task.Delay(2500).ConfigureAwait(false);

        Assert.That(string.Join('\n', Host.Cloud.Requests.Select(r => r.Body)), Does.Not.Contain("Wire the acme escrow"), "the Keep-local project's Brief stayed local");
        Assert.That(session.Agenda.Following(Ollo.Live.Agenda.AgendaKinds.Brief, _ => true), Is.Empty);
    }

    /// <summary>Notes as the local fake model writes them, with one tag and one action item of your choosing.</summary>
    private static string Notes(string tag, string task) =>
        System.Text.Json.JsonSerializer.Serialize(new
        {
            title = "Fake meeting title",
            gist = "Notes",
            summary = "They talked.",
            decisions = new[] { new { text = "Ship it", turns = new[] { 1 } } },
            actionItems = new[] { new { owner = "You", task, turns = new[] { 1 } } },
            questions = Array.Empty<string>(),
            tags = new[] { tag },
            misheard = Array.Empty<object>(),
        });

    [Test]
    public async Task TheKey_NeverAppearsInLogs_Answers_OrUrls_EvenWhenTheProviderRefusesIt()
    {
        Start();
        var sha = await Host.Transcribed("logged").ConfigureAwait(false);
        await Host.Summarized(sha).ConfigureAwait(false);
        Host.Cloud.Key = "another key";
        await Host.Do("summarizeMeeting", $"{{ sha256: \"{sha}\" }}", CloudHost.UserKey).ConfigureAwait(false);
        await Host.WaitFor(sha, "SummarizeFailed").ConfigureAwait(false);
        using var settings = await Host.Post("query { discover { app { settings { settings { name value secret } } } } }").ConfigureAwait(false);

        Assert.That(Host.Cloud.Requests.First(r => r.Key is not null).Key, Is.EqualTo(CloudHost.CloudKey), "the key went in its header");
        Assert.That(Host.Logs.Lines, Is.Not.Empty);
        Assert.That(Host.Logs.Lines.Where(l => l.Contains(CloudHost.CloudKey, StringComparison.Ordinal)), Is.Empty);
        Assert.That(Host.Cloud.Requests.Select(r => r.Url.ToString()), Has.None.Contains(CloudHost.CloudKey));
        Assert.That(settings.RootElement.ToString(), Does.Not.Contain(CloudHost.CloudKey));
        Assert.That(settings.RootElement.ToString(), Does.Contain("Cloud:ApiKey"));
    }

    [Test]
    public async Task ARateLimit_IsWaitedOut_AsTheProviderSays()
    {
        Start();
        await Host.Health().ConfigureAwait(false);
        Host.Cloud.Fail = (System.Net.HttpStatusCode.TooManyRequests, 1, TimeSpan.FromSeconds(1));
        var sha = await Host.Transcribed("rate limited").ConfigureAwait(false);

        await Host.Summarized(sha).ConfigureAwait(false);

        Assert.That((await Host.Summary(sha).ConfigureAwait(false)).GetProperty("where").GetString(), Is.EqualTo("cloud"));
    }

    [TestCase("", "sk-x", "", "agreed", TestName = "A cloud provider nobody agreed to stops the app at startup")]
    [TestCase("2026-12-02", "", "", "API key", TestName = "A cloud provider without a key stops the app at startup")]
    [TestCase("2026-12-02", "sk-x", "/run/model.sock", "server deployment", TestName = "The server deployment refuses a cloud model")]
    public void ABadCloudSetup_StopsTheApp(string consent, string key, string socket, string why)
    {
        var root = Path.Combine(Path.GetTempPath(), "ollo-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            using var app = new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program>().WithWebHostBuilder(host =>
                host.UseSetting("Ollo:DataRoot", root)
                    .UseSetting("Ollo:ModelSocket", socket)
                    .UseSetting("Ollo:Cloud:Provider", "anthropic")
                    .UseSetting("Ollo:Cloud:Consent", consent)
                    .UseSetting("Ollo:Cloud:ApiKey", key)
            );

            Assert.That(() => app.CreateClient(), Throws.InstanceOf<InvalidOperationException>().With.Message.Contains(why));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static void LiveSay(Ollo.Live.LiveSession session, params string[] texts)
    {
        var at = 0.0;
        foreach (var text in texts)
        {
            session.Heard("Call", at, at + 5, text);
            at += 5;
        }
    }

    private static async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 80 && !done(); i++)
            await Task.Delay(250).ConfigureAwait(false);
        Assert.That(done(), Is.True);
    }
}
