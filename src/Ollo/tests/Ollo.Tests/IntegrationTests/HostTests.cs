using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Ollo.Audio;
using Ollo.Tests.Fakes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Ollo.Tests.IntegrationTests;

/// <summary>
/// Starts the real host on a fresh SQLite file, with the speech tools faked, and drives a meeting over GraphQL the
/// way the Mac's sync job and the user would.
/// </summary>
[TestFixture]
public class HostTests
{
    private const string SyncKey = "test-sync-key-0123456789abcdef0123456789";
    private const string UserKey = "test-user-key-0123456789abcdef0123456789";

    private string _root = "";
    private FakeTools _tools = new();
    private WebApplicationFactory<Program>? _app;

    [SetUp]
    public void Start()
    {
        _root = Path.Combine(Path.GetTempPath(), "ollo-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _tools = new FakeTools();
        var tools = _tools;
        _app = new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
            host.UseEnvironment("Production")
                .UseSetting("Ollo:DataRoot", _root)
                .UseSetting("Ollo:Keys:Sync", SyncKey)
                .UseSetting("Ollo:Keys:User", UserKey)
                .UseSetting("Ollo:ModelUrl", "http://127.0.0.1:9/v1") // no LM Studio here: summaries never start
                .ConfigureServices(services =>
                    services.Replace(ServiceDescriptor.Singleton<IToolRunner>(tools))
                )
        );
    }

    [TearDown]
    public async ValueTask Stop()
    {
        if (_app is not null)
            await _app.DisposeAsync().ConfigureAwait(false);
        Directory.Delete(_root, recursive: true);
    }

    [Test]
    public async Task Health_Answers()
    {
        var response = await App.CreateClient().GetAsync("/trax/health").ConfigureAwait(false);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [TestCase("http://localhost/", HttpStatusCode.OK)]
    [TestCase("http://127.0.0.1:5400/", HttpStatusCode.OK)]
    [TestCase("http://[::1]:5400/", HttpStatusCode.OK)]
    [TestCase("http://rebound.example/", HttpStatusCode.BadRequest)]
    public async Task OnlyTheAllowedHostNames_AreAnswered_HealthChecksToo(string address, HttpStatusCode expected)
    {
        using var client = App.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri(address) });

        using var response = await client.GetAsync(new Uri("/trax/health", UriKind.Relative)).ConfigureAwait(false);

        Assert.That(response.StatusCode, Is.EqualTo(expected));
    }

    [Test]
    public async Task AllowedHostsStar_AnswersAnyName_AndASetListReplacesTheLoopbackNames()
    {
        await using var any = App.WithWebHostBuilder(host => host.UseSetting("Ollo:AllowedHosts", "*"));
        await using var named = App.WithWebHostBuilder(host => host.UseSetting("Ollo:AllowedHosts", "ollo.example.ts.net; localhost"));

        Assert.That(await HealthAt(any, "http://rebound.example/").ConfigureAwait(false), Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await HealthAt(named, "https://ollo.example.ts.net/").ConfigureAwait(false), Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await HealthAt(named, "http://127.0.0.1:5400/").ConfigureAwait(false), Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task ThePage_RunsOnlyItsOwnScripts_AndNeitherItNorTheConsoleIsFramed()
    {
        using var client = App.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        using var page = await client.GetAsync(new Uri("/", UriKind.Relative)).ConfigureAwait(false);
        using var console = await client.GetAsync(new Uri("/trax/dashboard/", UriKind.Relative)).ConfigureAwait(false);

        var policy = string.Join(", ", page.Headers.GetValues("Content-Security-Policy"));
        Assert.That(policy, Does.StartWith("default-src 'none';").And.Contain("frame-ancestors 'none'").And.Contain("script-src 'self' blob:;"));
        Assert.That(page.Headers.GetValues("X-Frame-Options"), Is.EqualTo(new[] { "DENY" }));
        Assert.That(console.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(console.Headers.GetValues("Content-Security-Policy").Count(), Is.EqualTo(1), "the console keeps its own policy");
        Assert.That(console.Headers.GetValues("X-Frame-Options"), Is.EqualTo(new[] { "DENY" }));
    }

    private static async Task<HttpStatusCode> HealthAt(WebApplicationFactory<Program> app, string address)
    {
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri(address) });
        using var response = await client.GetAsync(new Uri("/trax/health", UriKind.Relative)).ConfigureAwait(false);
        return response.StatusCode;
    }

    [Test]
    public async Task AnnounceThenArrived_TranscribesTheMeeting()
    {
        var sha = await DropInIntake("hello").ConfigureAwait(false);

        var announced = await Command("announceMeeting", Announce(sha), SyncKey).ConfigureAwait(false);
        Assert.That(announced, Is.EqualTo(("Announced", (string?)null)));

        var arrived = await Command("meetingArrived", $"{{ sha256: \"{sha}\" }}", SyncKey).ConfigureAwait(false);
        Assert.That(arrived, Is.EqualTo(("Transcribing", (string?)null)));

        var state = await WaitWhileTranscribing(sha).ConfigureAwait(false);
        Assert.That(state, Is.EqualTo("Transcribed"));

        var transcript = await File.ReadAllTextAsync(Path.Combine(_root, "transcripts", sha + ".md")).ConfigureAwait(false);
        Assert.That(File.Exists(Path.Combine(_root, "intake", sha)), Is.False, "the recording is deleted once transcribed");
        Assert.That(transcript, Does.StartWith("**Speaker 1** [0:00:00] words in 00000.wav"));
        Assert.That(transcript, Does.Contain("**Speaker 2** [0:00:20] words in 00001.wav words in 00002.wav"));
        Assert.That(Directory.Exists(Path.Combine(_root, "work", sha)), Is.False, "the work folder is removed");
    }

    [Test]
    public async Task AFailedRun_LandsInTranscribeFailed_AndRetryRunsItAgain()
    {
        _tools.FailDiarization = true;
        var sha = await DropInIntake("fails once").ConfigureAwait(false);
        await Command("announceMeeting", Announce(sha), SyncKey).ConfigureAwait(false);
        await Command("meetingArrived", $"{{ sha256: \"{sha}\" }}", SyncKey).ConfigureAwait(false);

        Assert.That(await WaitWhileTranscribing(sha).ConfigureAwait(false), Is.EqualTo("TranscribeFailed"));

        _tools.FailDiarization = false;
        var retry = await Command("retryMeeting", $"{{ sha256: \"{sha}\" }}", UserKey).ConfigureAwait(false);
        Assert.That(retry, Is.EqualTo(("Transcribing", (string?)null)));
        Assert.That(await WaitWhileTranscribing(sha).ConfigureAwait(false), Is.EqualTo("Transcribed"));
    }

    [Test]
    public async Task AnnouncingTheSameAudioTwice_IsADuplicate()
    {
        var sha = Sha("same");
        await Command("announceMeeting", Announce(sha), SyncKey).ConfigureAwait(false);

        var again = await Command("announceMeeting", Announce(sha), SyncKey).ConfigureAwait(false);

        Assert.That(again, Is.EqualTo(("Announced", (string?)"DUPLICATE")));
    }

    [Test]
    public async Task Arrived_WithAFileThatDoesNotMatch_IsRefused_AndNothingIsQueued()
    {
        var sha = Sha("announced");
        await Command("announceMeeting", Announce(sha), SyncKey).ConfigureAwait(false);
        Directory.CreateDirectory(Path.Combine(_root, "intake"));
        await File.WriteAllTextAsync(Path.Combine(_root, "intake", sha), "something else").ConfigureAwait(false);

        var arrived = await Command("meetingArrived", $"{{ sha256: \"{sha}\" }}", SyncKey).ConfigureAwait(false);

        Assert.That(arrived.Problem, Is.EqualTo("HASH_MISMATCH"));
        Assert.That(_tools.Calls, Is.Empty);
    }

    [Test]
    public async Task Arrived_BeforeAnnounce_IsNotFound()
    {
        var sha = await DropInIntake("never announced").ConfigureAwait(false);

        var arrived = await Command("meetingArrived", $"{{ sha256: \"{sha}\" }}", SyncKey).ConfigureAwait(false);

        Assert.That(arrived.Problem, Is.EqualTo("NOT_FOUND"));
    }

    [Test]
    public async Task Discard_FromAnnounced_Discards_AndThenArrivedHasNoTransition()
    {
        var sha = await DropInIntake("discard me").ConfigureAwait(false);
        await Command("announceMeeting", Announce(sha), SyncKey).ConfigureAwait(false);

        var discard = await Command("discardMeeting", $"{{ sha256: \"{sha}\" }}", UserKey).ConfigureAwait(false);
        Assert.That(File.Exists(Path.Combine(_root, "intake", sha)), Is.False, "a discarded meeting's recording is deleted");
        await DropInIntake("discard me").ConfigureAwait(false); // a late copy lands anyway: the machine still refuses it
        var arrived = await Command("meetingArrived", $"{{ sha256: \"{sha}\" }}", SyncKey).ConfigureAwait(false);

        Assert.That(discard, Is.EqualTo(("Discarded", (string?)null)));
        Assert.That(arrived.Problem, Is.EqualTo("NO_TRANSITION"));
    }

    [TestCase("discardMeeting", SyncKey, TestName = "The sync key cannot discard")]
    [TestCase("retryMeeting", SyncKey, TestName = "The sync key cannot retry")]
    [TestCase("announceMeeting", UserKey, TestName = "The user key cannot announce")]
    [TestCase("meetingArrived", UserKey, TestName = "The user key cannot say a file arrived")]
    [TestCase("announceMeeting", null, TestName = "No key cannot announce")]
    public async Task EachRole_MayOnlyMakeItsOwnMoves(string mutation, string? key)
    {
        var sha = Sha("roles");
        var input = string.Equals(mutation, "announceMeeting", StringComparison.Ordinal) ? Announce(sha) : $"{{ sha256: \"{sha}\" }}";

        using var response = await Post(Mutation(mutation, input), key).ConfigureAwait(false);

        Assert.That(ErrorCodes(response), Does.Contain("TRAX_AUTHORIZATION"));
    }

    [Test]
    public async Task Operations_NeedTheUserKey()
    {
        const string query = "query { operations { health { status } } }";

        using var sync = await Post(query, SyncKey).ConfigureAwait(false);

        Assert.That(ErrorCodes(sync), Is.Not.Empty, "the sync key holds no Operator role");
    }

    private WebApplicationFactory<Program> App => _app ?? throw new InvalidOperationException("Not started.");

    private static string Announce(string sha) =>
        $"{{ fileName: \"standup.m4a\", sizeBytes: 1234, sha256: \"{sha}\" }}";

    private static string Sha(string content) =>
        Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(content)));

    private async Task<string> DropInIntake(string content)
    {
        var sha = Sha(content);
        Directory.CreateDirectory(Path.Combine(_root, "intake"));
        await File.WriteAllTextAsync(Path.Combine(_root, "intake", sha), content).ConfigureAwait(false);
        return sha;
    }

    /// <summary>
    /// Reads the meeting's state by announcing it again, which answers DUPLICATE with the state. Trax has no host API
    /// that reads a system instance (README, open questions), so this is the one read this slice has.
    /// </summary>
    private async Task<string?> WaitWhileTranscribing(string sha)
    {
        for (var i = 0; i < 120; i++)
        {
            var (state, _) = await Command("announceMeeting", Announce(sha), SyncKey).ConfigureAwait(false);
            if (!string.Equals(state, "Transcribing", StringComparison.Ordinal))
                return state;
            await Task.Delay(500).ConfigureAwait(false);
        }
        return "Transcribing";
    }

    private static string Mutation(string name, string input) =>
        $"mutation {{ dispatch {{ {name}(input: {input}) {{ output {{ state problem }} }} }} }}";

    private async Task<(string? State, string? Problem)> Command(string name, string input, string key)
    {
        using var response = await Post(Mutation(name, input), key).ConfigureAwait(false);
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
                .Select(e =>
                    e.TryGetProperty("extensions", out var ext) && ext.TryGetProperty("code", out var code)
                        ? code.GetString()
                        : null
                )
                .ToList()
            : [];
}
