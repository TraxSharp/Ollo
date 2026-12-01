using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ollo.Audio;
using Ollo.Tests.Fakes;
using Ollo.Trains.Health;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Ollo.Tests.IntegrationTests;

/// <summary>
/// A Mac whose speech tools are not downloaded yet: the timeline says so, a recording waits for them instead of
/// failing, and the health train transcribes it once they appear. The real host, with its own empty SttRoot (the tools
/// "appear" as empty files there) and the tools themselves faked.
/// </summary>
[TestFixture]
public class SpeechToolsTests
{
    private const string UserKey = "test-user-key-0123456789abcdef0123456789";

    private static readonly byte[] Audio = Encoding.UTF8.GetBytes("a recording made before the download");
    private static readonly string AudioSha = Convert.ToHexStringLower(SHA256.HashData(Audio));

    private string _root = "";
    private string _stt = "";
    private FakeTools _tools = new();
    private WebApplicationFactory<Program>? _app;

    [SetUp]
    public void Start()
    {
        _root = Path.Combine(Path.GetTempPath(), "ollo-tests-" + Guid.NewGuid().ToString("N"));
        _stt = Path.Combine(_root, "stt");
        Directory.CreateDirectory(_stt);
        _tools = new FakeTools();
        var tools = _tools;
        _app = new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
            host.UseEnvironment("Production")
                .UseSetting("Ollo:DataRoot", Path.Combine(_root, "data"))
                .UseSetting("Ollo:SttRoot", _stt)
                .UseSetting("Ollo:Keys:Sync", "test-sync-key-0123456789abcdef0123456789")
                .UseSetting("Ollo:Keys:User", UserKey)
                .UseSetting("Ollo:ModelUrl", "http://127.0.0.1:9/v1") // no model server here: summaries never start
                .ConfigureServices(services => services.Replace(ServiceDescriptor.Singleton<IToolRunner>(tools)))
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
    public async Task WithoutTheTools_ARecordingWaitsForThem_AndTheTimelineSaysSo()
    {
        Assert.That(await Record().ConfigureAwait(false), Is.EqualTo(("WaitingForTools", (string?)null)));

        var health = await Health().ConfigureAwait(false);

        Assert.That(health.Note, Does.Contain("1 waiting for the speech tools").And.Contain("sherpa-onnx-offline"));
        var (ready, state) = await Timeline().ConfigureAwait(false);
        Assert.That(ready, Is.False);
        Assert.That(state, Is.EqualTo("WaitingForTools"));
        Assert.That(_tools.Calls, Is.Empty, "nothing was run that could only fail");
    }

    [Test]
    public async Task WhenTheToolsAppear_TheWaitingRecording_IsTranscribed()
    {
        await Record().ConfigureAwait(false);
        await Health().ConfigureAwait(false);

        await DownloadTheTools().ConfigureAwait(false);
        Assert.That((await Timeline().ConfigureAwait(false)).Ready, Is.True);
        var health = await Health().ConfigureAwait(false);

        Assert.That(health.Note, Does.Contain("started transcribing 1"));
        Assert.That(await StateWhen(s => s is "Transcribed" or "TranscribeFailed").ConfigureAwait(false), Is.EqualTo("Transcribed"));
    }

    [Test]
    public async Task ARetry_WithoutTheTools_WaitsForThem()
    {
        await DownloadTheTools().ConfigureAwait(false);
        _tools.FailDiarization = true;
        Assert.That(await Record().ConfigureAwait(false), Is.EqualTo(("Transcribing", (string?)null)));
        Assert.That(await StateWhen(s => s is "TranscribeFailed").ConfigureAwait(false), Is.EqualTo("TranscribeFailed"));

        Directory.Delete(Path.Combine(_stt, "sherpa"), recursive: true);

        Assert.That(await Do("retryMeeting", $"{{ sha256: \"{AudioSha}\" }}").ConfigureAwait(false), Is.EqualTo(("WaitingForTools", (string?)null)));
    }

    [Test]
    public async Task LiveText_WithoutTheTools_IsRefused_AndTheRecordingGoesOn()
    {
        Assert.That(await Do("startLive", "{ id: \"0123456789abcdef0123456789abcdef\" }").ConfigureAwait(false), Is.EqualTo(((string?)null, "NO_SPEECH_TOOLS")));

        Assert.That(await Record().ConfigureAwait(false), Is.EqualTo(("WaitingForTools", (string?)null)));
    }

    private WebApplicationFactory<Program> App => _app ?? throw new InvalidOperationException("Not started.");

    /// <summary>The page's recorder: start, upload, and say it is uploaded. Answers recordingUploaded's state.</summary>
    private async Task<(string? State, string? Problem)> Record()
    {
        var start = $"{{ fileName: \"Recording 2026-11-29 10.00.ogg\", sizeBytes: {Audio.Length}, sha256: \"{AudioSha}\", recordedAt: \"2026-11-29T10:00:00Z\" }}";
        Assert.That(await Do("startRecording", start).ConfigureAwait(false), Is.EqualTo(("Announced", (string?)null)));
        var client = App.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", UserKey);
        using (var content = new ByteArrayContent(Audio))
        using (var put = await client.PutAsync(new Uri($"/recordings/{AudioSha}", UriKind.Relative), content).ConfigureAwait(false))
            Assert.That(put.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        return await Do("recordingUploaded", $"{{ sha256: \"{AudioSha}\" }}").ConfigureAwait(false);
    }

    /// <summary>What the Mac app's download leaves under SttRoot, as empty files: the tools themselves are faked.</summary>
    private async Task DownloadTheTools()
    {
        foreach (var file in App.Services.GetRequiredService<SpeechTools>().Files())
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file) ?? _stt);
            await File.WriteAllTextAsync(file, "").ConfigureAwait(false);
        }
    }

    private async Task<HealthOutput> Health()
    {
        var scope = App.Services.CreateAsyncScope();
        await using var _ = scope.ConfigureAwait(false);
        return await scope.ServiceProvider.GetRequiredService<IHealthTrain>().Run(new HealthInput()).ConfigureAwait(false);
    }

    private async Task<(bool Ready, string? State)> Timeline()
    {
        using var response = await Post("query { discover { meetings { timeline { speechToolsReady meetings { sha256 state } } } } }").ConfigureAwait(false);
        var timeline = response.RootElement.GetProperty("data").GetProperty("discover").GetProperty("meetings").GetProperty("timeline");
        var meeting = timeline.GetProperty("meetings").EnumerateArray().FirstOrDefault(m => string.Equals(m.GetProperty("sha256").GetString(), AudioSha, StringComparison.Ordinal));
        return (timeline.GetProperty("speechToolsReady").GetBoolean(), meeting.ValueKind == JsonValueKind.Object ? meeting.GetProperty("state").GetString() : null);
    }

    private async Task<string?> StateWhen(Func<string?, bool> done)
    {
        for (var i = 0; i < 120; i++)
        {
            var (_, state) = await Timeline().ConfigureAwait(false);
            if (done(state))
                return state;
            await Task.Delay(250).ConfigureAwait(false);
        }
        return (await Timeline().ConfigureAwait(false)).State;
    }

    private async Task<(string? State, string? Problem)> Do(string name, string input)
    {
        using var response = await Post($"mutation {{ dispatch {{ {name}(input: {input}) {{ output {{ state problem }} }} }} }}").ConfigureAwait(false);
        Assert.That(response.RootElement.TryGetProperty("errors", out _), Is.False, response.RootElement.ToString());
        var output = response.RootElement.GetProperty("data").GetProperty("dispatch").GetProperty(name).GetProperty("output");
        return (Str(output, "state"), Str(output, "problem"));
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private async Task<JsonDocument> Post(string query)
    {
        var client = App.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", UserKey);
        var response = await client.PostAsJsonAsync("/trax/graphql", new { query }).ConfigureAwait(false);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
    }
}
