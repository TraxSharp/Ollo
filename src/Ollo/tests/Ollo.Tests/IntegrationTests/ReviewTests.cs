using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ollo.Audio;
using Ollo.Summaries;
using Ollo.Tests.Fakes;
using Ollo.Trains.Health;
using Ollo.Trains.Live.Tag;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Trax.Mediator.Services.TrainBus;

namespace Ollo.Tests.IntegrationTests;

/// <summary>
/// The checks after a summary, with the decision model and the embedding model faked: notes against the transcript,
/// open action items and decisions of the project's earlier meetings, suggested corrections, the brief before a
/// meeting, and the live tags.
/// </summary>
[TestFixture]
public class ReviewTests
{
    private const string SyncKey = "test-sync-key-0123456789abcdef0123456789";
    private const string UserKey = "test-user-key-0123456789abcdef0123456789";

    private string _root = "";
    private FakeModel _model = new();
    private FakeTools _tools = new();
    private WebApplicationFactory<Program>? _app;

    [SetUp]
    public void Start()
    {
        _root = Path.Combine(Path.GetTempPath(), "ollo-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _model = new FakeModel();
        _tools = new FakeTools();
        var model = _model;
        var tools = _tools;
        _app = new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
            host.UseEnvironment("Production")
                .UseSetting("Ollo:DataRoot", _root)
                .UseSetting("Ollo:Keys:Sync", SyncKey)
                .UseSetting("Ollo:Keys:User", UserKey)
                .UseSetting("Ollo:DecisionModel", FakeModel.DecisionModel)
                .UseSetting("Ollo:EmbeddingModel", FakeModel.EmbeddingModel)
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
    public async Task TheNotes_CiteTheTranscript_AndTheDecisionModelChecksThem()
    {
        var sha = await Summarized("cited").ConfigureAwait(false);

        var summary = await Summary(sha, "decisionNotes { text at maybe } actionItems { task at maybe } skipped").ConfigureAwait(false);
        Assert.That(summary.GetProperty("decisionNotes")[0].GetProperty("maybe").GetBoolean(), Is.False);
        Assert.That(summary.GetProperty("decisionNotes")[0].GetProperty("at").GetDouble(), Is.Zero, "turn 1 starts the recording");
        Assert.That(summary.GetProperty("actionItems")[0].GetProperty("maybe").GetBoolean(), Is.False);
        Assert.That(summary.GetProperty("skipped").GetArrayLength(), Is.Zero);
        var asked = _model.Decisions.Where(d => d.Questions.Contains("Supported")).ToList();
        Assert.That(asked, Has.Count.EqualTo(2), "one check for the decision, one for the action item");
        Assert.That(asked[0].State, Does.Contain("#1 [0:00]").And.Contain("Ship it"));
    }

    [Test]
    public async Task AnItemTheTranscriptDoesNotBackUp_IsAMaybe()
    {
        _model.Decide = (key, _) => new JsonObject { ["type"] = "noul", ["noul"] = string.Equals(key, "Supported", StringComparison.Ordinal) ? 0.1 : 0.9 };

        var sha = await Summarized("unbacked").ConfigureAwait(false);

        var summary = await Summary(sha, "decisionNotes { maybe } actionItems { maybe }").ConfigureAwait(false);
        Assert.That(summary.GetProperty("decisionNotes")[0].GetProperty("maybe").GetBoolean(), Is.True);
        Assert.That(summary.GetProperty("actionItems")[0].GetProperty("maybe").GetBoolean(), Is.True);
        Assert.That(await File.ReadAllTextAsync(Path.Combine(_root, "summaries", sha + ".md")).ConfigureAwait(false), Does.Contain("## Maybe"));
    }

    [Test]
    public async Task WithoutTheDecisionModel_TheNotesAreKept_AndTheCheckIsNamed()
    {
        _model.Decide = (_, _) => throw new HttpRequestException("down");

        var sha = await Summarized("nodecider").ConfigureAwait(false);

        var summary = await Summary(sha, "gist skipped decisionNotes { maybe }").ConfigureAwait(false);
        Assert.That(summary.GetProperty("gist").GetString(), Is.EqualTo("Notes 1"));
        Assert.That(summary.GetProperty("skipped")[0].GetString(), Does.Contain("against the transcript"));
        Assert.That(summary.GetProperty("decisionNotes")[0].GetProperty("maybe").GetBoolean(), Is.False, "unchecked is not maybe");
    }

    [Test]
    public async Task ALaterMeeting_FollowsUpTheProjectsOpenItems_AndSpotsReversedDecisions()
    {
        var project = await CreateProject("Launch").ConfigureAwait(false);
        var first = await Summarized("first", project, "2026-11-01T10:00:00Z").ConfigureAwait(false);
        _tools.Words = "I already did send the notes";
        _model.Decide = (_, q) =>
            string.Equals(q["type"]?.GetValue<string>(), "choice", StringComparison.Ordinal)
                ? new JsonObject { ["type"] = "choice", ["choice"] = "Done", ["confidence"] = 0.9 }
                : new JsonObject { ["type"] = "noul", ["noul"] = 0.9 };

        var second = await Summarized("second", project, "2026-11-08T10:00:00Z").ConfigureAwait(false);

        var summary = await Summary(second, "followUps { fromSha256 task status closed } reversals { earlier earlierSha256 }").ConfigureAwait(false);
        var followUp = summary.GetProperty("followUps")[0];
        Assert.That(followUp.GetProperty("fromSha256").GetString(), Is.EqualTo(first));
        Assert.That(followUp.GetProperty("task").GetString(), Is.EqualTo("Send the notes"));
        Assert.That(followUp.GetProperty("status").GetString(), Is.EqualTo("Done"));
        Assert.That(followUp.GetProperty("closed").GetBoolean(), Is.True);
        Assert.That(summary.GetProperty("reversals")[0].GetProperty("earlierSha256").GetString(), Is.EqualTo(first));
        Assert.That(await Done(first).ConfigureAwait(false), Is.True, "the earlier meeting's item is ticked");

        using var brief = await Post($"query {{ discover {{ meetings {{ brief(input: {{ projectKey: \"{project}\" }}) {{ openItems {{ sha256 text }} decisions {{ text }} }} }} }} }}", UserKey).ConfigureAwait(false);
        var b = Data(brief).GetProperty("meetings").GetProperty("brief");
        Assert.That(b.GetProperty("openItems").EnumerateArray().Select(i => i.GetProperty("sha256").GetString()), Is.EqualTo(new[] { second }), "the ticked one is gone");
        Assert.That(b.GetProperty("decisions").GetArrayLength(), Is.EqualTo(2));
    }

    [Test]
    public async Task AMeetingInNoProject_GetsATitleAndAProjectSuggested()
    {
        var project = await CreateProject("Launch").ConfigureAwait(false);
        await Summarized("filed", project, "2026-11-01T10:00:00Z").ConfigureAwait(false);

        var sha = await Summarized("unfiled").ConfigureAwait(false);

        var summary = await Summary(sha, "suggestedTitle suggestedProject { key name }").ConfigureAwait(false);
        Assert.That(summary.GetProperty("suggestedTitle").GetString(), Is.EqualTo("Fake meeting title"));
        Assert.That(summary.GetProperty("suggestedProject").GetProperty("key").GetString(), Is.EqualTo(project));
        Assert.That(_model.Decisions.Single(d => d.Questions.Contains("BelongsTo")).State, Does.Contain("Launch"));
    }

    [Test]
    public async Task TheTimeline_SaysWhichModelsTheServerHas()
    {
        await Health().ConfigureAwait(false);

        using var response = await Post("query { discover { meetings { timeline { models { role name connected checkedAt } } } } }", UserKey).ConfigureAwait(false);

        var models = Data(response).GetProperty("meetings").GetProperty("timeline").GetProperty("models").EnumerateArray().ToList();
        Assert.That(models.Select(m => m.GetProperty("role").GetString()), Is.EqualTo(new[] { "summaries", "decisions", "search" }));
        Assert.That(models[0].GetProperty("connected").GetBoolean(), Is.True, "the fake lists the chat model");
        Assert.That(models[1].GetProperty("connected").GetBoolean(), Is.False, "and nothing else");
        Assert.That(models[0].GetProperty("checkedAt").ValueKind, Is.EqualTo(JsonValueKind.String));
    }

    [Test]
    public async Task AMeetingInNoProject_IsNotComparedWithOthers()
    {
        await Summarized("loose-one").ConfigureAwait(false);
        var sha = await Summarized("loose-two").ConfigureAwait(false);

        var summary = await Summary(sha, "followUps { task } reversals { earlier }").ConfigureAwait(false);
        Assert.That(summary.GetProperty("followUps").GetArrayLength(), Is.Zero);
        Assert.That(summary.GetProperty("reversals").GetArrayLength(), Is.Zero);
        Assert.That(_model.Decisions.Any(d => d.Questions.Contains("ItemStatus") || d.Questions.Contains("Reverses")), Is.False);
    }

    [Test]
    public async Task AMisheardWord_IsSuggested_AndCanBeDismissed()
    {
        _model.Answer = JsonSerializer.Serialize(new
        {
            gist = "Notes",
            summary = "They talked.",
            decisions = Array.Empty<object>(),
            actionItems = Array.Empty<object>(),
            questions = Array.Empty<string>(),
            tags = new[] { "misc" },
            misheard = new object[] { new { heard = "words", meant = "Wordz", turn = 1 }, new { heard = "not said", meant = "X", turn = 1 } },
        });

        await Summarized("misheard").ConfigureAwait(false);

        var corrections = await Corrections().ConfigureAwait(false);
        var suggested = corrections.GetProperty("suggestions");
        Assert.That(suggested.GetArrayLength(), Is.EqualTo(1), "words not in the turn are never suggested");
        Assert.That(suggested[0].GetProperty("meant").GetString(), Is.EqualTo("Wordz"));
        Assert.That(_model.Decisions.Single(d => d.Questions.Contains("Misheard")).State, Does.Contain("words in"));

        using var saved = await Post("mutation { dispatch { saveCorrections(input: { rules: [], dismissed: [\"words\"] }) { output { problem } } } }", UserKey).ConfigureAwait(false);
        Assert.That(ErrorCodes(saved), Is.Empty, saved.RootElement.ToString());
        corrections = await Corrections().ConfigureAwait(false);
        Assert.That(corrections.GetProperty("suggestions").GetArrayLength(), Is.Zero);
        Assert.That(corrections.GetProperty("dismissed")[0].GetString(), Is.EqualTo("words"));
    }

    [Test]
    public async Task TheSearchIndex_IsBuilt_AndQuestionsReadItsClosestPassages()
    {
        var sha = await Summarized("indexed").ConfigureAwait(false);
        Assert.That(File.Exists(Path.Combine(_root, "index", sha + ".json")), Is.True);
        _model.Answer = """{ "answer": "Words were said.", "sources": [1] }""";

        using var response = await Post("query { discover { meetings { ask(input: { question: \"which words were said?\" }) { answer problem } } } }", UserKey).ConfigureAwait(false);

        Assert.That(Data(response).GetProperty("meetings").GetProperty("ask").GetProperty("answer").GetString(), Is.EqualTo("Words were said."));
        Assert.That(_model.Prompts.Last(), Does.Contain("Passage closest to the question"));
    }

    [Test]
    public async Task AMeetingSummarizedBeforeSearch_IsIndexedByTheHealthTrain()
    {
        var sha = await Summarized("backfill").ConfigureAwait(false);
        File.Delete(Path.Combine(_root, "index", sha + ".json"));

        var health = await Health().ConfigureAwait(false);

        Assert.That(health.Note, Does.Contain($"indexed {sha[..8]}"));
        Assert.That(File.Exists(Path.Combine(_root, "index", sha + ".json")), Is.True);
    }

    [Test]
    public async Task TheLiveTagger_AsksAboutTheLastLines_InOneRequest()
    {
        var scope = App.Services.CreateAsyncScope();
        await using var _ = scope.ConfigureAwait(false);
        var tags = await scope.ServiceProvider.GetRequiredService<ITrainBus>()
            .RunAsync<LiveTags>(new LiveWindow { Before = "[0:01] You: hi", LastLines = "[0:05] Call: OK, we go with Postgres." })
            .ConfigureAwait(false);

        Assert.That(tags, Is.EqualTo(new LiveTags(0.9, 0.9, 0.9)));
        var asked = _model.Decisions.Single();
        Assert.That(asked.Questions, Is.EquivalentTo(new[] { "DecisionSettled", "ActionAgreed", "QuestionOpen" }));
        Assert.That(asked.State, Does.Contain("Postgres"));
    }

    private WebApplicationFactory<Program> App => _app ?? throw new InvalidOperationException("Not started.");

    private async Task<string> Summarized(string content, string? project = null, string? recordedAt = null)
    {
        var sha = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)));
        await Do("announceMeeting", $"{{ fileName: \"{content}.m4a\", sizeBytes: {content.Length}, sha256: \"{sha}\" }}", SyncKey).ConfigureAwait(false);
        await File.WriteAllTextAsync(Path.Combine(_root, "intake", sha), content).ConfigureAwait(false);
        await Do("meetingArrived", $"{{ sha256: \"{sha}\" }}", SyncKey).ConfigureAwait(false);
        Assert.That(await WaitFor(sha, "Transcribed").ConfigureAwait(false), Is.EqualTo("Transcribed"));
        if (project is not null)
            Assert.That((await Do("editMeeting", $"{{ sha256: \"{sha}\", title: \"{content}\", projectKey: \"{project}\", recordedAt: \"{recordedAt}\" }}", UserKey).ConfigureAwait(false)).Problem, Is.Null);
        await Health().ConfigureAwait(false);
        Assert.That(await WaitFor(sha, "Summarized").ConfigureAwait(false), Is.EqualTo("Summarized"));
        await Health().ConfigureAwait(false);
        return sha;
    }

    private async Task<HealthOutput> Health()
    {
        var scope = App.Services.CreateAsyncScope();
        await using var _ = scope.ConfigureAwait(false);
        return await scope.ServiceProvider.GetRequiredService<IHealthTrain>().Run(new HealthInput()).ConfigureAwait(false);
    }

    private async Task<string> CreateProject(string name)
    {
        using var response = await Post($"mutation {{ dispatch {{ createProject(input: {{ name: \"{name}\" }}) {{ output {{ key problem }} }} }} }}", UserKey).ConfigureAwait(false);
        Assert.That(ErrorCodes(response), Is.Empty, response.RootElement.ToString());
        return response.RootElement.GetProperty("data").GetProperty("dispatch").GetProperty("createProject").GetProperty("output").GetProperty("key").GetString()
            ?? throw new AssertionException("no key");
    }

    private async Task<bool> Done(string sha)
    {
        using var response = await Post("query { discover { meetings { notes { meetings { sha256 actionItems { done } } } } } }", UserKey).ConfigureAwait(false);
        return Data(response).GetProperty("meetings").GetProperty("notes").GetProperty("meetings").EnumerateArray()
            .Single(m => string.Equals(m.GetProperty("sha256").GetString(), sha, StringComparison.Ordinal))
            .GetProperty("actionItems")[0].GetProperty("done").GetBoolean();
    }

    private async Task<JsonElement> Corrections()
    {
        using var response = await Post("query { discover { app { corrections { suggestions { heard meant line sha256 } dismissed } } } }", UserKey).ConfigureAwait(false);
        return Data(response).GetProperty("app").GetProperty("corrections").Clone();
    }

    private async Task<string?> WaitFor(string sha, string state)
    {
        string? now = null;
        for (var i = 0; i < 120 && !string.Equals(now, state, StringComparison.Ordinal); i++)
        {
            using var response = await Post("query { discover { meetings { timeline { meetings { sha256 state } } } } }", UserKey).ConfigureAwait(false);
            now = Data(response).GetProperty("meetings").GetProperty("timeline").GetProperty("meetings").EnumerateArray()
                .Where(m => string.Equals(m.GetProperty("sha256").GetString(), sha, StringComparison.Ordinal))
                .Select(m => m.GetProperty("state").GetString())
                .FirstOrDefault();
            if (!string.Equals(now, state, StringComparison.Ordinal))
                await Task.Delay(250).ConfigureAwait(false);
        }
        return now;
    }

    private async Task<JsonElement> Summary(string sha, string fields)
    {
        using var response = await Post($"query {{ discover {{ meetings {{ summary(input: {{ sha256: \"{sha}\" }}) {{ {fields} }} }} }} }}", UserKey).ConfigureAwait(false);
        return Data(response).GetProperty("meetings").GetProperty("summary").Clone();
    }

    private async Task<(string? State, string? Problem)> Do(string name, string input, string key)
    {
        using var response = await Post($"mutation {{ dispatch {{ {name}(input: {input}) {{ output {{ state problem }} }} }} }}", key).ConfigureAwait(false);
        Assert.That(ErrorCodes(response), Is.Empty, response.RootElement.ToString());
        var output = response.RootElement.GetProperty("data").GetProperty("dispatch").GetProperty(name).GetProperty("output");
        return (Str(output, "state"), Str(output, "problem"));
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static JsonElement Data(JsonDocument response)
    {
        Assert.That(ErrorCodes(response), Is.Empty, response.RootElement.ToString());
        return response.RootElement.GetProperty("data").GetProperty("discover");
    }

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
