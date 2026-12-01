using System.Net.Http.Json;
using System.Text.Json;
using Ollo.Audio;
using Ollo.Tests.Fakes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Ollo.Tests.IntegrationTests;

/// <summary>The vault as the Mac's sync job reports it: a remote never keeps credentials.</summary>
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

    [TestCase("https://me:token@example.com/me/notes.git", "https://example.com/me/notes.git", TestName = "A remote's user and token are not kept")]
    [TestCase("https://token@example.com:8443/notes.git", "https://example.com:8443/notes.git", TestName = "A remote's token alone is not kept")]
    [TestCase("ssh://git@example.com/me/notes.git", "ssh://example.com/me/notes.git", TestName = "An ssh URL's user is not kept")]
    [TestCase("git@example.com:me/notes.git", "git@example.com:me/notes.git", TestName = "An scp-style remote is kept as it is")]
    [TestCase("https://example.com/me/notes@v2.git", "https://example.com/me/notes@v2.git", TestName = "An @ in a remote's path is kept")]
    public async Task ARemote_IsKeptWithoutCredentials(string remote, string kept)
    {
        await Report(remote).ConfigureAwait(false);

        Assert.That((await Vault().ConfigureAwait(false)).GetProperty("remote").GetString(), Is.EqualTo(kept));
    }

    private WebApplicationFactory<Program> App => _app ?? throw new InvalidOperationException("Not started.");

    private async Task Report(string remote) =>
        Assert.That((await Do("reportVault", $"{{ remote: \"{remote}\", changed: [], changedFiles: 0 }}", SyncKey).ConfigureAwait(false)).Problem, Is.Null);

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
