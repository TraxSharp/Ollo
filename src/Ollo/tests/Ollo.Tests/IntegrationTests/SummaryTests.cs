using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ollo.Audio;
using Ollo.Summaries;
using Ollo.Tests.Fakes;
using Ollo.Trains.Health;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Ollo.Tests.IntegrationTests;

/// <summary>
/// Summaries: the health train moves the ModelLink and starts the summary of a transcribed meeting, the Summarize train
/// asks the model (faked as LM Studio) and the page reads the result. The health train is run by the test, not waited for.
/// </summary>
[TestFixture]
public class SummaryTests
{
    private const string SyncKey = "test-sync-key-0123456789abcdef0123456789";
    private const string UserKey = "test-user-key-0123456789abcdef0123456789";

    private string _root = "";
    private FakeModel _model = new();
    private WebApplicationFactory<Program>? _app;

    private void Start(int partChars = 140_000, bool onDemand = false)
    {
        _root = Path.Combine(Path.GetTempPath(), "ollo-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _model = new FakeModel { Studio = onDemand };
        var model = _model;
        var tools = new FakeTools();
        _app = new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
            host.UseEnvironment("Production")
                .UseSetting("Ollo:DataRoot", _root)
                .UseSetting("Ollo:Keys:Sync", SyncKey)
                .UseSetting("Ollo:Keys:User", UserKey)
                .UseSetting("Ollo:DecisionModel", FakeModel.DecisionModel)
                .UseSetting("Ollo:EmbeddingModel", FakeModel.EmbeddingModel)
                .UseSetting("Ollo:SummaryPartChars", partChars.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .UseSetting("Ollo:ModelOnDemand", onDemand ? "true" : "false")
                .UseSetting("Ollo:ModelIdleMinutes", "0")
                .ConfigureServices(services =>
                {
                    services.Replace(ServiceDescriptor.Singleton<IToolRunner>(tools));
                    services.AddHttpClient<ModelClient>().ConfigurePrimaryHttpMessageHandler(() => model).SetHandlerLifetime(Timeout.InfiniteTimeSpan);
                    services.AddHttpClient(Ollo.Decisions.Deciders.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => model).SetHandlerLifetime(Timeout.InfiniteTimeSpan);
                })
        );
    }

    [TearDown]
    public async ValueTask Stop()
    {
        if (_app is not null)
            await _app.DisposeAsync().ConfigureAwait(false);
        _model.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    [Test]
    public async Task ATranscribedMeeting_IsSummarized_OnceTheModelIsUp()
    {
        Start();
        var sha = await Transcribed("one").ConfigureAwait(false);

        var health = await Health().ConfigureAwait(false);

        Assert.That(health.Summarizing, Is.EqualTo(sha));
        Assert.That(await WaitFor(sha, "Summarized").ConfigureAwait(false), Is.EqualTo("Summarized"));
        var summary = await Summary(sha).ConfigureAwait(false);
        Assert.That(summary.GetProperty("ready").GetBoolean(), Is.True);
        Assert.That(summary.GetProperty("gist").GetString(), Is.EqualTo("Notes 1"));
        Assert.That(summary.GetProperty("actionItems")[0].GetProperty("owner").GetString(), Is.EqualTo("You"));
        Assert.That(await File.ReadAllTextAsync(Path.Combine(_root, "summaries", sha + ".md")).ConfigureAwait(false), Does.Contain("## Action items"));

        Assert.That((await Health().ConfigureAwait(false)).Model, Is.EqualTo("Available"), "the claim is released once no summary runs");
        var timeline = await Timeline().ConfigureAwait(false);
        Assert.That(timeline.GetProperty("model").GetString(), Is.EqualTo("Available"));
        Assert.That(timeline.GetProperty("meetings")[0].GetProperty("gist").GetString(), Is.EqualTo("Notes 1"));
        Assert.That(_model.Prompts.Single(), Does.Contain("Speaker 1:").And.Contain("Meeting: one"));
    }

    [Test]
    public async Task WithTheModelLoadedOnDemand_ADownloadedModelIsUp_LoadedOnce_AndUnloadedOnlyOnceTheSummaryIsDone()
    {
        Start(onDemand: true);
        var sha = await Transcribed("on-demand").ConfigureAwait(false);
        var answering = new TaskCompletionSource();
        _model.Hold = answering.Task;

        var health = await Health().ConfigureAwait(false);
        Assert.That(health.Summarizing, Is.EqualTo(sha), "LM Studio does not list an unloaded model, but it is downloaded");
        for (var i = 0; i < 120 && _model.Loads == 0; i++)
            await Task.Delay(250).ConfigureAwait(false);
        Assert.That(_model.Loads, Is.EqualTo(1));

        Assert.That((await Health().ConfigureAwait(false)).Note, Does.Contain("a summary is already running"));
        Assert.That(_model.Unloads, Is.Zero, "never while a meeting is summarizing");

        answering.SetResult();
        Assert.That(await WaitFor(sha, "Summarized").ConfigureAwait(false), Is.EqualTo("Summarized"));
        Assert.That((await Health().ConfigureAwait(false)).Model, Is.EqualTo("Available"));
        Assert.That(_model.Unloads, Is.EqualTo(1), "unloaded once idle");
        Assert.That(_model.Loaded, Is.False);
        Assert.That((await Health().ConfigureAwait(false)).Model, Is.EqualTo("Available"), "still up, unloaded");
        Assert.That(_model.Loads, Is.EqualTo(1), "loaded once");
        Assert.That(_model.Unloads, Is.EqualTo(1));
    }

    [Test]
    public async Task WithTheModelDown_TheMeetingWaits_AndSummarizeNowIsRefused()
    {
        Start();
        var sha = await Transcribed("two").ConfigureAwait(false);
        _model.Up = false;

        Assert.That((await Health().ConfigureAwait(false)).Model, Is.EqualTo("Unavailable"));

        Assert.That(await StateOf(sha).ConfigureAwait(false), Is.EqualTo("Transcribed"));
        Assert.That((await Do("summarizeMeeting", $"{{ sha256: \"{sha}\" }}", UserKey).ConfigureAwait(false)).Problem, Is.EqualTo("MODEL_UNAVAILABLE"));

        _model.Up = true;
        Assert.That((await Health().ConfigureAwait(false)).Summarizing, Is.EqualTo(sha), "summarized as soon as the model is back");
    }

    [Test]
    public async Task AnUnreadableAnswer_FailsTheSummary_AndSummarizeAgainRecovers()
    {
        Start();
        var sha = await Transcribed("three").ConfigureAwait(false);
        _model.Answer = "I'd be happy to summarize! The meeting";
        await Health().ConfigureAwait(false);
        Assert.That(await WaitFor(sha, "SummarizeFailed").ConfigureAwait(false), Is.EqualTo("SummarizeFailed"));
        await Health().ConfigureAwait(false);

        _model.Answer = null;
        Assert.That(await Do("summarizeMeeting", $"{{ sha256: \"{sha}\" }}", UserKey).ConfigureAwait(false), Is.EqualTo(("Summarizing", (string?)null)));

        Assert.That(await WaitFor(sha, "Summarized").ConfigureAwait(false), Is.EqualTo("Summarized"));
    }

    [Test]
    public async Task ATranscriptTooLongForOneCall_IsSummarizedInParts_ThenMerged()
    {
        Start(partChars: 40);
        var sha = await Transcribed("four").ConfigureAwait(false);

        await Health().ConfigureAwait(false);
        await WaitFor(sha, "Summarized").ConfigureAwait(false);

        var prompts = _model.Prompts.ToList();
        Assert.That(prompts, Has.Count.EqualTo(3));
        Assert.That(prompts[0], Does.Contain("part 1 of 2"));
        Assert.That(prompts[2], Does.Contain("Merge them"));
    }

    [Test]
    public async Task ASummarysTags_AreAddedOnce_AndARemovedOneStaysRemoved()
    {
        Start();
        var sha = await Transcribed("tags").ConfigureAwait(false);
        await Health().ConfigureAwait(false);
        await WaitFor(sha, "Summarized").ConfigureAwait(false);

        await Health().ConfigureAwait(false);
        Assert.That(await Tags(sha).ConfigureAwait(false), Is.EqualTo(new[] { "budget", "q3-roadmap" }));
        Assert.That(_model.Prompts.Single(), Does.Not.Contain("Existing tags"), "no other meeting had tags yet");

        await Do("editMeeting", $"{{ sha256: \"{sha}\", tags: [\"q3-roadmap\", \"mine\"] }}", UserKey).ConfigureAwait(false);
        await Health().ConfigureAwait(false);
        Assert.That(await Tags(sha).ConfigureAwait(false), Is.EqualTo(new[] { "q3-roadmap", "mine" }), "budget was removed and is not added back");
    }

    [Test]
    public async Task ActionItems_AreListed_AndTickingOneMarksItDone()
    {
        Start();
        var sha = await Transcribed("actions").ConfigureAwait(false);
        await Health().ConfigureAwait(false);
        await WaitFor(sha, "Summarized").ConfigureAwait(false);

        Assert.That(await Do("setActionDone", $"{{ sha256: \"{sha}\", task: \"Send the notes\", done: true }}", UserKey).ConfigureAwait(false), Is.EqualTo(("Filed", (string?)null)));

        using var response = await Post("query { discover { meetings { notes { meetings { sha256 gist decisions actionItems { owner task done } } } } } }", UserKey).ConfigureAwait(false);
        Assert.That(ErrorCodes(response), Is.Empty, response.RootElement.ToString());
        var m = response.RootElement.GetProperty("data").GetProperty("discover").GetProperty("meetings").GetProperty("notes").GetProperty("meetings")[0];
        Assert.That(m.GetProperty("decisions")[0].GetString(), Is.EqualTo("Ship it"));
        Assert.That(m.GetProperty("actionItems")[0].GetProperty("done").GetBoolean(), Is.True);
    }

    [Test]
    public async Task ReviewingItems_DismissedOnesLeaveTheNotes_KeptOnesStay()
    {
        Start();
        var sha = await Transcribed("review").ConfigureAwait(false);
        await Health().ConfigureAwait(false);
        await WaitFor(sha, "Summarized").ConfigureAwait(false);

        const string NotesQuery = "query { discover { meetings { notes { meetings { decisions actionItems { task } toReview } } } } }";
        using (var before = await Post(NotesQuery, UserKey).ConfigureAwait(false))
            Assert.That(Notes(before).GetProperty("toReview").GetInt32(), Is.EqualTo(2), "one decision and one action item to look at");

        Assert.That(await Do("reviewItem", $"{{ sha256: \"{sha}\", kind: \"decision\", text: \"Ship it\", keep: false }}", UserKey).ConfigureAwait(false), Is.EqualTo(("Filed", (string?)null)));
        Assert.That(await Do("reviewItem", $"{{ sha256: \"{sha}\", kind: \"action\", text: \"send the notes\", keep: true }}", UserKey).ConfigureAwait(false), Is.EqualTo(("Filed", (string?)null)));
        Assert.That((await Do("reviewItem", $"{{ sha256: \"{sha}\", kind: \"idea\", text: \"x\", keep: true }}", UserKey).ConfigureAwait(false)).Item2, Is.EqualTo("BAD_KIND"));

        using (var after = await Post(NotesQuery, UserKey).ConfigureAwait(false))
        {
            var m = Notes(after);
            Assert.That(m.GetProperty("decisions").GetArrayLength(), Is.EqualTo(0), "the dismissed decision is gone");
            Assert.That(m.GetProperty("actionItems")[0].GetProperty("task").GetString(), Is.EqualTo("Send the notes"));
            Assert.That(m.GetProperty("toReview").GetInt32(), Is.EqualTo(0));
        }

        using var summary = await Post($"query {{ discover {{ meetings {{ summary(input: {{ sha256: \"{sha}\" }}) {{ decisions reviewed {{ kind text keep }} }} }} }} }}", UserKey).ConfigureAwait(false);
        var s = summary.RootElement.GetProperty("data").GetProperty("discover").GetProperty("meetings").GetProperty("summary");
        Assert.That(s.GetProperty("decisions")[0].GetString(), Is.EqualTo("Ship it"), "the summary keeps everything, to undo from");
        Assert.That(s.GetProperty("reviewed").GetArrayLength(), Is.EqualTo(2));

        // Forgetting the choice brings it back to be reviewed.
        await Do("reviewItem", $"{{ sha256: \"{sha}\", kind: \"decision\", text: \"Ship it\" }}", UserKey).ConfigureAwait(false);
        using var again = await Post(NotesQuery, UserKey).ConfigureAwait(false);
        Assert.That(Notes(again).GetProperty("toReview").GetInt32(), Is.EqualTo(1));
    }

    private static JsonElement Notes(JsonDocument response) =>
        response.RootElement.GetProperty("data").GetProperty("discover").GetProperty("meetings").GetProperty("notes").GetProperty("meetings")[0];

    [Test]
    public async Task Search_FindsTranscriptLines_AndSummaries()
    {
        Start();
        var sha = await Transcribed("search").ConfigureAwait(false);
        await Health().ConfigureAwait(false);
        await WaitFor(sha, "Summarized").ConfigureAwait(false);

        using var response = await Post("query { discover { meetings { search(input: { text: \"WORDS IN 00001\" }) { hits { sha256 where speaker snippet } more } } } }", UserKey).ConfigureAwait(false);
        Assert.That(ErrorCodes(response), Is.Empty, response.RootElement.ToString());
        var hits = response.RootElement.GetProperty("data").GetProperty("discover").GetProperty("meetings").GetProperty("search").GetProperty("hits");
        Assert.That(hits.GetArrayLength(), Is.EqualTo(1));
        Assert.That(hits[0].GetProperty("where").GetString(), Is.EqualTo("transcript"));
        Assert.That(hits[0].GetProperty("speaker").GetString(), Is.Not.Empty);

        using var decision = await Post("query { discover { meetings { search(input: { text: \"ship\" }) { hits { where } } } } }", UserKey).ConfigureAwait(false);
        var where = decision.RootElement.GetProperty("data").GetProperty("discover").GetProperty("meetings").GetProperty("search").GetProperty("hits")[0].GetProperty("where").GetString();
        Assert.That(where, Is.EqualTo("decision"));
    }

    private async Task<string?[]> Tags(string sha)
    {
        using var response = await Post("query { discover { meetings { timeline { meetings { sha256 tags } } } } }", UserKey).ConfigureAwait(false);
        return response.RootElement.GetProperty("data").GetProperty("discover").GetProperty("meetings").GetProperty("timeline").GetProperty("meetings")
            .EnumerateArray()
            .Where(m => string.Equals(m.GetProperty("sha256").GetString(), sha, StringComparison.Ordinal))
            .SelectMany(m => m.GetProperty("tags").EnumerateArray().Select(t => t.GetString()))
            .ToArray();
    }

    [TestCase("query { discover { meetings { summary(input: { sha256: \"x\" }) { ready } } } }", TestName = "The sync key cannot read a summary")]
    [TestCase("query { discover { meetings { notes { meetings { sha256 } } } } }", TestName = "The sync key cannot read the notes")]
    [TestCase("query { discover { meetings { search(input: { text: \"xx\" }) { more } } } }", TestName = "The sync key cannot search")]
    [TestCase("mutation { dispatch { summarizeMeeting(input: { sha256: \"x\" }) { output { state } } } }", TestName = "The sync key cannot start a summary")]
    public async Task TheSyncKey_CannotSummarize(string document)
    {
        Start();

        using var response = await Post(document, SyncKey).ConfigureAwait(false);

        Assert.That(ErrorCodes(response), Does.Contain("TRAX_AUTHORIZATION"));
    }

    private WebApplicationFactory<Program> App => _app ?? throw new InvalidOperationException("Not started.");

    private async Task<HealthOutput> Health()
    {
        var scope = App.Services.CreateAsyncScope();
        await using var _ = scope.ConfigureAwait(false);
        return await scope.ServiceProvider.GetRequiredService<IHealthTrain>().Run(new HealthInput()).ConfigureAwait(false);
    }

    private async Task<string> Transcribed(string content)
    {
        var sha = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)));
        Directory.CreateDirectory(Path.Combine(_root, "intake"));
        await Do("announceMeeting", $"{{ fileName: \"{content}.m4a\", sizeBytes: {content.Length}, sha256: \"{sha}\" }}", SyncKey).ConfigureAwait(false);
        await File.WriteAllTextAsync(Path.Combine(_root, "intake", sha), content).ConfigureAwait(false);
        await Do("meetingArrived", $"{{ sha256: \"{sha}\" }}", SyncKey).ConfigureAwait(false);
        Assert.That(await WaitFor(sha, "Transcribed").ConfigureAwait(false), Is.EqualTo("Transcribed"));
        return sha;
    }

    private async Task<string?> WaitFor(string sha, string state)
    {
        string? now = null;
        for (var i = 0; i < 120 && !string.Equals(now, state, StringComparison.Ordinal); i++)
        {
            now = await StateOf(sha).ConfigureAwait(false);
            if (!string.Equals(now, state, StringComparison.Ordinal))
                await Task.Delay(250).ConfigureAwait(false);
        }
        return now;
    }

    private async Task<string?> StateOf(string sha) =>
        (await Timeline().ConfigureAwait(false))
            .GetProperty("meetings")
            .EnumerateArray()
            .Where(m => string.Equals(m.GetProperty("sha256").GetString(), sha, StringComparison.Ordinal))
            .Select(m => m.GetProperty("state").GetString())
            .FirstOrDefault();

    private async Task<JsonElement> Timeline()
    {
        using var response = await Post("query { discover { meetings { timeline { model meetings { sha256 state gist } } } } }", UserKey).ConfigureAwait(false);
        Assert.That(ErrorCodes(response), Is.Empty, response.RootElement.ToString());
        return response.RootElement.GetProperty("data").GetProperty("discover").GetProperty("meetings").GetProperty("timeline").Clone();
    }

    private async Task<JsonElement> Summary(string sha)
    {
        using var response = await Post(
                $"query {{ discover {{ meetings {{ summary(input: {{ sha256: \"{sha}\" }}) {{ ready gist summary decisions actionItems {{ owner task }} questions model }} }} }} }}",
                UserKey
            )
            .ConfigureAwait(false);
        Assert.That(ErrorCodes(response), Is.Empty, response.RootElement.ToString());
        return response.RootElement.GetProperty("data").GetProperty("discover").GetProperty("meetings").GetProperty("summary").Clone();
    }

    private async Task<(string? State, string? Problem)> Do(string name, string input, string key)
    {
        using var response = await Post($"mutation {{ dispatch {{ {name}(input: {input}) {{ output {{ state problem }} }} }} }}", key)
            .ConfigureAwait(false);
        Assert.That(ErrorCodes(response), Is.Empty, response.RootElement.ToString());
        var output = response.RootElement.GetProperty("data").GetProperty("dispatch").GetProperty(name).GetProperty("output");
        return (Str(output, "state"), Str(output, "problem"));
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private async Task<JsonDocument> Post(string query, string? apiKey)
    {
        var client = App.CreateClient();
        if (apiKey is not null)
            client.DefaultRequestHeaders.Add("X-Api-Key", apiKey);
        var response = await client.PostAsJsonAsync("/trax/graphql", new { query }).ConfigureAwait(false);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
    }

    private static List<string?> ErrorCodes(JsonDocument response) =>
        response.RootElement.TryGetProperty("errors", out var errors)
            ? errors
                .EnumerateArray()
                .Select(e => e.TryGetProperty("extensions", out var ext) && ext.TryGetProperty("code", out var code) ? code.GetString() : null)
                .ToList()
            : [];
}
