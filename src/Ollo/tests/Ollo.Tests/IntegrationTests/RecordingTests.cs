using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ollo.Audio;
using Ollo.Tests.Fakes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Ollo.Tests.IntegrationTests;

/// <summary>
/// The page's recorder: startRecording, the upload to <c>PUT /recordings/{sha256}</c>, recordingUploaded, and the
/// transcript labelling you from the call. The real host on a fresh SQLite file, speech tools faked.
/// </summary>
[TestFixture]
public class RecordingTests
{
    private const string SyncKey = "test-sync-key-0123456789abcdef0123456789";
    private const string UserKey = "test-user-key-0123456789abcdef0123456789";

    private static readonly byte[] Audio = Encoding.UTF8.GetBytes("two channels of opus, honest");
    private static readonly string AudioSha = Convert.ToHexStringLower(SHA256.HashData(Audio));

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
    public async Task ARecording_IsStarted_Uploaded_AndTranscribed_WithYouLabelled()
    {
        Assert.That(await StartRecording().ConfigureAwait(false), Is.EqualTo(("Announced", (string?)null)));

        using (var put = await Put(AudioSha, Audio, UserKey).ConfigureAwait(false))
            Assert.That(put.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        Assert.That(await File.ReadAllBytesAsync(Path.Combine(_root, "intake", AudioSha)).ConfigureAwait(false), Is.EqualTo(Audio));
        Assert.That(Directory.GetFiles(Path.Combine(_root, "intake")), Has.Length.EqualTo(1), "no part file left");

        Assert.That(await Do("recordingUploaded", $"{{ sha256: \"{AudioSha}\" }}", UserKey).ConfigureAwait(false), Is.EqualTo(("Transcribing", (string?)null)));
        var lines = await TranscriptWhenReady().ConfigureAwait(false);

        // The fake diarizer: speaker_01 for 0–20 s, speaker_00 after; the fake channels: you loud for the first 20 s.
        Assert.That(lines.Select(l => l.Speaker).Distinct(StringComparer.Ordinal), Is.EqualTo(new[] { "You", "Speaker 1" }));
        Assert.That(lines[0].Speaker, Is.EqualTo("You"));
        Assert.That(_tools.Calls.Count(c => string.Equals(c, "ffmpeg", StringComparison.Ordinal)), Is.GreaterThanOrEqualTo(2), "the mono mix and the channel split");
    }

    [Test]
    public async Task ASyncJobFile_IsNotSplit_AndHasNoYou()
    {
        var announce = $"{{ fileName: \"standup.m4a\", sizeBytes: {Audio.Length}, sha256: \"{AudioSha}\" }}";
        Assert.That((await Do("announceMeeting", announce, SyncKey).ConfigureAwait(false)).State, Is.EqualTo("Announced"));
        await File.WriteAllBytesAsync(Path.Combine(_root, "intake", AudioSha), Audio).ConfigureAwait(false);
        await Do("meetingArrived", $"{{ sha256: \"{AudioSha}\" }}", SyncKey).ConfigureAwait(false);

        var lines = await TranscriptWhenReady().ConfigureAwait(false);

        Assert.That(lines.Select(l => l.Speaker).Distinct(StringComparer.Ordinal), Is.EqualTo(new[] { "Speaker 1", "Speaker 2" }));
        Assert.That(File.Exists(Path.Combine(_root, "work", AudioSha, "left.pcm")), Is.False);
    }

    [Test]
    public async Task AnUpload_BeforeStart_IsNoMeeting()
    {
        using var put = await Put(AudioSha, Audio, UserKey).ConfigureAwait(false);

        Assert.That(put.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(await Problem(put).ConfigureAwait(false), Is.EqualTo("NO_MEETING"));
    }

    [Test]
    public async Task AnUpload_OfTheWrongSize_IsRefused_AndNothingLands()
    {
        await StartRecording().ConfigureAwait(false);

        using var put = await Put(AudioSha, [.. Audio, 0x00], UserKey).ConfigureAwait(false);

        Assert.That(put.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await Problem(put).ConfigureAwait(false), Is.EqualTo("BAD_SIZE"));
        Assert.That(Directory.GetFiles(Path.Combine(_root, "intake")), Is.Empty);
    }

    [Test]
    public async Task AnUpload_WhoseBytesDoNotMatchTheHash_IsRefused_AndNothingLands()
    {
        await StartRecording().ConfigureAwait(false);
        var other = Audio.ToArray();
        other[0] ^= 0xff;

        using var put = await Put(AudioSha, other, UserKey).ConfigureAwait(false);

        Assert.That(put.StatusCode, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
        Assert.That(await Problem(put).ConfigureAwait(false), Is.EqualTo("HASH_MISMATCH"));
        Assert.That(Directory.GetFiles(Path.Combine(_root, "intake")), Is.Empty);
    }

    [Test]
    public async Task AnUpload_AfterArrival_IsNotAnnounced()
    {
        await StartRecording().ConfigureAwait(false);
        using (await Put(AudioSha, Audio, UserKey).ConfigureAwait(false)) { }
        await Do("recordingUploaded", $"{{ sha256: \"{AudioSha}\" }}", UserKey).ConfigureAwait(false);

        using var again = await Put(AudioSha, Audio, UserKey).ConfigureAwait(false);

        Assert.That(again.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(await Problem(again).ConfigureAwait(false), Is.EqualTo("NOT_ANNOUNCED"));
    }

    [Test]
    public async Task TheSyncKey_MayUpload_ForAFileFromTheInbox()
    {
        await StartRecording().ConfigureAwait(false);

        using var put = await Put(AudioSha, Audio, SyncKey).ConfigureAwait(false);

        Assert.That(put.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
    }

    [TestCase(null, HttpStatusCode.Unauthorized, TestName = "No key cannot upload a recording")]
    [TestCase("not-a-key-0123456789abcdef0123456789abcdef", HttpStatusCode.Unauthorized, TestName = "A wrong key cannot upload a recording")]
    public async Task WithoutAKey_NothingIsUploaded(string? key, HttpStatusCode expected)
    {
        await StartRecording().ConfigureAwait(false);

        using var put = await Put(AudioSha, Audio, key).ConfigureAwait(false);

        Assert.That(put.StatusCode, Is.EqualTo(expected));
        Assert.That(Directory.GetFiles(Path.Combine(_root, "intake")), Is.Empty);
    }

    [TestCase("startRecording", TestName = "The sync key cannot start a recording")]
    [TestCase("recordingUploaded", TestName = "The sync key cannot say a recording arrived")]
    public async Task TheSyncKey_CannotRecord(string mutation)
    {
        var input = string.Equals(mutation, "startRecording", StringComparison.Ordinal)
            ? $"{{ fileName: \"r.ogg\", sizeBytes: 1, sha256: \"{AudioSha}\", recordedAt: \"2026-11-29T10:00:00Z\" }}"
            : $"{{ sha256: \"{AudioSha}\" }}";
        using var response = await Post($"mutation {{ dispatch {{ {mutation}(input: {input}) {{ output {{ state }} }} }} }}", SyncKey)
            .ConfigureAwait(false);

        Assert.That(ErrorCodes(response), Does.Contain("TRAX_AUTHORIZATION"));
    }

    [Test]
    public async Task StartingTheSameRecordingTwice_IsADuplicate_StillAnnounced()
    {
        await StartRecording().ConfigureAwait(false);

        Assert.That(await StartRecording().ConfigureAwait(false), Is.EqualTo(("Announced", "DUPLICATE")));
    }

    private WebApplicationFactory<Program> App => _app ?? throw new InvalidOperationException("Not started.");

    private Task<(string? State, string? Problem)> StartRecording() =>
        Do(
            "startRecording",
            $"{{ fileName: \"Recording 2026-11-29 10.00.ogg\", sizeBytes: {Audio.Length}, sha256: \"{AudioSha}\", recordedAt: \"2026-11-29T10:00:00Z\" }}",
            UserKey
        );

    private async Task<HttpResponseMessage> Put(string sha, byte[] body, string? key)
    {
        var client = App.CreateClient();
        if (key is not null)
            client.DefaultRequestHeaders.Add("X-Api-Key", key);
        using var content = new ByteArrayContent(body);
        content.Headers.ContentType = new("audio/ogg");
        return await client.PutAsync(new Uri($"/recordings/{sha}", UriKind.Relative), content).ConfigureAwait(false);
    }

    private static async Task<string?> Problem(HttpResponseMessage response)
    {
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        return doc.RootElement.GetProperty("problem").GetString();
    }

    private async Task<List<(string Speaker, string Text)>> TranscriptWhenReady()
    {
        var query = $"query {{ discover {{ meetings {{ transcript(input: {{ sha256: \"{AudioSha}\" }}) {{ ready lines {{ speaker text }} }} }} }} }}";
        for (var i = 0; i < 120; i++)
        {
            using var response = await Post(query, UserKey).ConfigureAwait(false);
            Assert.That(ErrorCodes(response), Is.Empty, response.RootElement.ToString());
            var transcript = response.RootElement.GetProperty("data").GetProperty("discover").GetProperty("meetings").GetProperty("transcript");
            if (transcript.GetProperty("ready").GetBoolean())
                return transcript
                    .GetProperty("lines")
                    .EnumerateArray()
                    .Select(l => (l.GetProperty("speaker").GetString() ?? "", l.GetProperty("text").GetString() ?? ""))
                    .ToList();
            await Task.Delay(250).ConfigureAwait(false);
        }
        throw new AssertionException("The transcript was never ready.");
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
