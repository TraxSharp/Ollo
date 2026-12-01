using System.Globalization;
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
/// The vault's sync, as the page and the Mac's sync job move it: Sync now, then started and finished or failed, and
/// what is refused on the way (a stale request, an unknown step, a remote that is not one). What the Mac sends is
/// bounded to what the vault keeps, and a remote never keeps credentials.
/// </summary>
[TestFixture]
public class VaultTests
{
    private const string SyncKey = "test-sync-key-0123456789abcdef0123456789";
    private const string UserKey = "test-user-key-0123456789abcdef0123456789";

    private string _root = "";
    private WebApplicationFactory<Program>? _app;

    [SetUp]
    public void Start()
    {
        _root = Path.Combine(Path.GetTempPath(), "ollo-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        var tools = new FakeTools();
        _app = new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
            host.UseEnvironment("Production")
                .UseSetting("Ollo:DataRoot", _root)
                .UseSetting("Ollo:Keys:Sync", SyncKey)
                .UseSetting("Ollo:Keys:User", UserKey)
                .UseSetting("Ollo:ModelUrl", "http://127.0.0.1:9/v1")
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
    public async Task SyncNow_IsStarted_ThenFinished_AndThePageSeesWhatItDid()
    {
        await Report("git@example.com:me/notes.git").ConfigureAwait(false);

        Assert.That(await Do("requestSync", "{}", UserKey).ConfigureAwait(false), Is.EqualTo(("SyncRequested", (string?)null)));
        Assert.That(await Do("requestSync", "{}", UserKey).ConfigureAwait(false), Is.EqualTo(("SyncRequested", "SYNCING")));
        var id = await RequestId().ConfigureAwait(false);
        Assert.That(await Progress(id, "started").ConfigureAwait(false), Is.EqualTo(("Syncing", (string?)null)));
        Assert.That(await Do("requestSync", "{}", UserKey).ConfigureAwait(false), Is.EqualTo(("Syncing", "SYNCING")));

        var changed = Sha("changed");
        var finished = await Progress(id, "finished", $"head: \"abc123\", pulled: 2, pushed: -1, conflicts: [\"Meetings/a.md\"], changed: [\"{changed}\", \"not-a-hash\"], changedFiles: 3")
            .ConfigureAwait(false);

        Assert.That(finished, Is.EqualTo(("Idle", (string?)null)));
        var vault = await Vault().ConfigureAwait(false);
        Assert.That(vault.GetProperty("state").GetString(), Is.EqualTo("Idle"));
        Assert.That(vault.GetProperty("syncedAt").ValueKind, Is.EqualTo(JsonValueKind.String));
        Assert.That(vault.GetProperty("pulled").GetInt32(), Is.EqualTo(2));
        Assert.That(vault.GetProperty("pushed").GetInt32(), Is.Zero, "never below zero");
        Assert.That(vault.GetProperty("conflicts").EnumerateArray().Select(c => c.GetString()), Is.EqualTo(new[] { "Meetings/a.md" }));
        Assert.That(vault.GetProperty("changed").EnumerateArray().Select(c => c.GetString()), Is.EqualTo(new[] { changed }), "only meetings' hashes");
        Assert.That(vault.GetProperty("changedFiles").GetInt32(), Is.EqualTo(3));
    }

    [Test]
    public async Task AFailedSync_IsFailed_WithTheEndOfGitsOutput_AndCanBeAskedAgain()
    {
        await Report("https://example.com/me/notes.git").ConfigureAwait(false);
        await Do("requestSync", "{}", UserKey).ConfigureAwait(false);
        var id = await RequestId().ConfigureAwait(false);
        await Progress(id, "started").ConfigureAwait(false);
        var output = new string('x', 2500) + "fatal: could not read from remote";

        Assert.That(await Progress(id, "failed", $"error: \"{output}\"").ConfigureAwait(false), Is.EqualTo(("Failed", (string?)null)));

        var vault = await Vault().ConfigureAwait(false);
        var error = vault.GetProperty("error").GetString() ?? "";
        Assert.That(error, Has.Length.EqualTo(2000));
        Assert.That(error, Does.EndWith("fatal: could not read from remote"), "the end is kept");
        Assert.That(vault.GetProperty("failedAt").ValueKind, Is.EqualTo(JsonValueKind.String));
        Assert.That(await Do("requestSync", "{}", UserKey).ConfigureAwait(false), Is.EqualTo(("SyncRequested", (string?)null)));
        Assert.That(await RequestId().ConfigureAwait(false), Is.Not.EqualTo(id), "a new request");
    }

    [Test]
    public async Task AStaleRequest_AnUnknownStep_AndAnUnknownVault_AreRefused()
    {
        Assert.That((await Progress("nothing-asked", "started").ConfigureAwait(false)).Problem, Is.EqualTo("NO_VAULT"));
        Assert.That((await Do("requestSync", "{}", UserKey).ConfigureAwait(false)).Problem, Is.EqualTo("NOT_SET_UP"));
        await Report("git@example.com:me/notes.git").ConfigureAwait(false);
        Assert.That((await Do("requestSync", "{ vault: \"other\" }", UserKey).ConfigureAwait(false)).Problem, Is.EqualTo("NO_VAULT"));
        await Do("requestSync", "{}", UserKey).ConfigureAwait(false);
        var id = await RequestId().ConfigureAwait(false);

        Assert.That(await Progress("an-older-request", "started").ConfigureAwait(false), Is.EqualTo(("SyncRequested", "STALE")));
        Assert.That(await Progress(id, "paused").ConfigureAwait(false), Is.EqualTo(("SyncRequested", "BAD_STEP")));
        Assert.That((await Progress(id, "finished").ConfigureAwait(false)).Problem, Is.EqualTo("NO_TRANSITION"), "not started yet");
        Assert.That((await Vault().ConfigureAwait(false)).GetProperty("state").GetString(), Is.EqualTo("SyncRequested"));
    }

    [Test]
    public async Task WhatTheMacSends_IsCutToWhatTheVaultKeeps_AndAllOfItAtOnceStillFits()
    {
        var conflicts = string.Join(", ", Enumerable.Range(0, 250).Select(i => "\"" + new string('c', 400) + i.ToString(CultureInfo.InvariantCulture) + "\""));
        var changed = string.Join(", ", Enumerable.Range(0, 2100).Select(i => "\"" + Sha(i.ToString(CultureInfo.InvariantCulture)) + "\""));
        Assert.That((await Do("reportVault", $"{{ remote: \"git@example.com:me/notes.git\", changed: [{changed}], changedFiles: 2100 }}", SyncKey).ConfigureAwait(false)).Problem, Is.Null);
        Assert.That((await Vault().ConfigureAwait(false)).GetProperty("changed").GetArrayLength(), Is.EqualTo(500));

        await Do("requestSync", "{}", UserKey).ConfigureAwait(false);
        var id = await RequestId().ConfigureAwait(false);
        await Progress(id, "started").ConfigureAwait(false);
        Assert.That((await Progress(id, "failed", $"error: \"{new string('e', 3000)}\"").ConfigureAwait(false)).Problem, Is.Null);
        await Do("requestSync", "{}", UserKey).ConfigureAwait(false);
        id = await RequestId().ConfigureAwait(false);
        await Progress(id, "started").ConfigureAwait(false);

        var finished = await Progress(id, "finished", $"head: \"{new string('h', 80)}\", conflicts: [{conflicts}], changed: [{changed}]").ConfigureAwait(false);

        Assert.That(finished, Is.EqualTo(("Idle", (string?)null)), "kept, cut to size, rather than refused");
        var vault = await Vault().ConfigureAwait(false);
        Assert.That(vault.GetProperty("conflicts").GetArrayLength(), Is.EqualTo(50));
        Assert.That(vault.GetProperty("conflicts").EnumerateArray().Select(c => c.GetString()?.Length), Is.All.EqualTo(300));
        Assert.That(vault.GetProperty("changed").GetArrayLength(), Is.EqualTo(500));
        Assert.That(vault.GetProperty("error").GetString(), Has.Length.EqualTo(2000), "the last failure's output is still there");
    }

    [TestCase("git@example.com:me/\u0007notes.git", TestName = "A remote with a control character is refused")]
    [TestCase("x", TestName = "A remote over 300 characters is refused")]
    public async Task ARemoteThatIsNotOne_IsRefused(string remote)
    {
        var sent = remote.Length == 1 ? "https://example.com/" + new string('x', 300) : remote;

        var answer = await Do("reportVault", $"{{ remote: {JsonSerializer.Serialize(sent)}, changed: [] }}", SyncKey).ConfigureAwait(false);

        Assert.That(answer.Problem, Is.EqualTo("BAD_REMOTE"));
    }

    [TestCase("https://me:token@example.com/me/notes.git", "https://example.com/me/notes.git", TestName = "A remote's user and token are not kept")]
    [TestCase("https://token@example.com:8443/notes.git", "https://example.com:8443/notes.git", TestName = "A remote's token alone is not kept")]
    [TestCase("ssh://git@example.com/me/notes.git", "ssh://example.com/me/notes.git", TestName = "An ssh URL's user is not kept")]
    [TestCase("git@example.com:me/notes.git", "git@example.com:me/notes.git", TestName = "An scp-style remote is kept as it is")]
    [TestCase("https://example.com/me/notes@v2.git", "https://example.com/me/notes@v2.git", TestName = "An @ in a remote's path is kept")]
    [TestCase("https://me@gitserver/notes.git", "https://gitserver/notes.git", TestName = "A remote's user is not kept on a one-word host")]
    [TestCase("https://me:ab/cd@example.com/me/notes.git", "https://example.com/me/notes.git", TestName = "A token with a slash in it is not kept")]
    [TestCase("https://me:a?b#c@example.com:8443/notes.git", "https://example.com:8443/notes.git", TestName = "A token with a question mark or hash in it is not kept")]
    [TestCase("https://ab/cd@example.com/me/notes@v2.git", "https://example.com/me/notes@v2.git", TestName = "A token alone with a slash in it is not kept, and the path's @ is")]
    [TestCase("https://me:tok@example.com/me/notes@v2.git", "https://example.com/me/notes@v2.git", TestName = "A token is not kept, and the path's @ is")]
    public async Task ARemote_IsKeptWithoutCredentials(string remote, string kept)
    {
        await Report(remote).ConfigureAwait(false);

        Assert.That((await Vault().ConfigureAwait(false)).GetProperty("remote").GetString(), Is.EqualTo(kept));
    }

    [Test]
    public async Task ASyncNobodyStarts_FailsWhenItsTimeIsUp_AndCanBeAskedAgain()
    {
        await Report("git@example.com:me/notes.git").ConfigureAwait(false);
        await Do("requestSync", "{}", UserKey).ConfigureAwait(false);

        TimeIsUp();

        Assert.That(await StateOnceTimersRun("Failed").ConfigureAwait(false), Is.EqualTo("Failed"), "the Mac never answered");
        Assert.That(await Do("requestSync", "{}", UserKey).ConfigureAwait(false), Is.EqualTo(("SyncRequested", (string?)null)));
    }

    [Test]
    public async Task ASyncThatNeverFinishes_FailsWhenItsTimeIsUp()
    {
        await Report("git@example.com:me/notes.git").ConfigureAwait(false);
        await Do("requestSync", "{}", UserKey).ConfigureAwait(false);
        await Progress(await RequestId().ConfigureAwait(false), "started").ConfigureAwait(false);

        TimeIsUp();

        Assert.That(await StateOnceTimersRun("Failed").ConfigureAwait(false), Is.EqualTo("Failed"), "the sync never finished");
    }

    [Test]
    public async Task ASyncStillWithinItsTime_IsLeftAlone()
    {
        await Report("git@example.com:me/notes.git").ConfigureAwait(false);
        await Do("requestSync", "{}", UserKey).ConfigureAwait(false);
        await Progress(await RequestId().ConfigureAwait(false), "started").ConfigureAwait(false);

        Assert.That(await StateOnceTimersRun("Failed", TimeSpan.FromSeconds(8)).ConfigureAwait(false), Is.EqualTo("Syncing"));
    }

    /// <summary>
    /// Makes the vault's pending timer due now, as 5 or 15 minutes going by would: Trax keeps the due time beside the
    /// snapshot on the database's clock, so the host's own TimeProvider can't move it.
    /// </summary>
    private void TimeIsUp()
    {
        using var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={Path.Combine(_root, "meetings.db")}");
        db.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "update snapshot_draft set due_at = '2000-01-01 00:00:00+00:00' where machine = 'vault' and due_at is not null";
        Assert.That(cmd.ExecuteNonQuery(), Is.EqualTo(1), "the vault has a timer pending");
    }

    /// <summary>Waits for the host's timer sweep to move the vault to <paramref name="want"/>, or for the time to be up.</summary>
    private async Task<string?> StateOnceTimersRun(string want, TimeSpan? within = null)
    {
        var start = TimeProvider.System.GetTimestamp();
        string? state;
        do
        {
            state = (await Vault().ConfigureAwait(false)).GetProperty("state").GetString();
            if (string.Equals(state, want, StringComparison.Ordinal))
                return state;
            await Task.Delay(250).ConfigureAwait(false);
        } while (TimeProvider.System.GetElapsedTime(start) < (within ?? TimeSpan.FromSeconds(30)));
        return state;
    }

    private WebApplicationFactory<Program> App => _app ?? throw new InvalidOperationException("Not started.");

    private static string Sha(string content) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)));

    private async Task Report(string remote) =>
        Assert.That((await Do("reportVault", $"{{ remote: \"{remote}\", changed: [], changedFiles: 0 }}", SyncKey).ConfigureAwait(false)).Problem, Is.Null);

    private Task<(string? State, string? Problem)> Progress(string id, string step, string? more = null) =>
        Do("syncProgress", $"{{ requestId: \"{id}\", step: \"{step}\"{(more is null ? "" : ", " + more)} }}", SyncKey);

    private async Task<string> RequestId()
    {
        using var response = await App.CreateClient().GetAsync(new Uri("/sync/state", UriKind.Relative)).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        return doc.RootElement.GetProperty("request").GetString() ?? throw new AssertionException("no request");
    }

    private async Task<JsonElement> Vault()
    {
        using var response = await Post(
                "query { discover { meetings { timeline { vault { state remote syncedAt failedAt changed changedFiles pulled pushed conflicts error } } } } }",
                UserKey
            )
            .ConfigureAwait(false);
        Assert.That(ErrorCodes(response), Is.Empty, response.RootElement.ToString());
        return response.RootElement.GetProperty("data").GetProperty("discover").GetProperty("meetings").GetProperty("timeline").GetProperty("vault").Clone();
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
