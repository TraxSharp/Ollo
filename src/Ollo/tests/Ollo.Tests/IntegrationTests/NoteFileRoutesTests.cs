using System.Net;
using Ollo.Audio;
using Ollo.Tests.Fakes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Ollo.Tests.IntegrationTests;

/// <summary>
/// The sync job's two file routes, <c>GET /notes/{sha256}</c> and <c>PUT /notes-in/{sha256}</c>: the sync key only,
/// a hash for a name, and a size limit.
/// </summary>
[TestFixture]
public class NoteFileRoutesTests
{
    private const string SyncKey = "test-sync-key-0123456789abcdef0123456789";
    private const string UserKey = "test-user-key-0123456789abcdef0123456789";
    private static readonly string Sha = new('a', 64);

    private string _root = "";
    private WebApplicationFactory<Program>? _app;

    /// <param name="relative">The data folder as a relative path, as appsettings has it by default.</param>
    private void Start(bool relative = false)
    {
        var name = "ollo-tests-" + Guid.NewGuid().ToString("N");
        _root = relative ? name : Path.Combine(Path.GetTempPath(), name);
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

    [TestCase(null, HttpStatusCode.Unauthorized, TestName = "No key cannot read a note")]
    [TestCase("not-a-key-0123456789abcdef0123456789abcdef", HttpStatusCode.Unauthorized, TestName = "A wrong key cannot read a note")]
    [TestCase(UserKey, HttpStatusCode.Forbidden, TestName = "The user key cannot read a note")]
    [TestCase(SyncKey, HttpStatusCode.OK, TestName = "The sync key reads a note")]
    public async Task ANote_IsTheSyncKeys(string? key, HttpStatusCode expected)
    {
        Start();
        await Offer("the note").ConfigureAwait(false);

        using var response = await Client(key).GetAsync(new Uri($"/notes/{Sha}", UriKind.Relative)).ConfigureAwait(false);

        Assert.That(response.StatusCode, Is.EqualTo(expected));
    }

    [TestCase(null, HttpStatusCode.Unauthorized, TestName = "No key cannot send a note in")]
    [TestCase(UserKey, HttpStatusCode.Forbidden, TestName = "The user key cannot send a note in")]
    [TestCase(SyncKey, HttpStatusCode.NoContent, TestName = "The sync key sends a note in")]
    public async Task SendingANoteIn_IsTheSyncKeys(string? key, HttpStatusCode expected)
    {
        Start();

        using var response = await Put(key, Sha, "an edit").ConfigureAwait(false);

        Assert.That(response.StatusCode, Is.EqualTo(expected));
        Assert.That(File.Exists(Path.Combine(_root, "notes-in", Sha)), Is.EqualTo(expected == HttpStatusCode.NoContent));
    }

    [Test]
    public async Task ANoteThatIsNotOffered_IsNotFound()
    {
        Start();

        using var response = await Client(SyncKey).GetAsync(new Uri($"/notes/{Sha}", UriKind.Relative)).ConfigureAwait(false);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task ANameThatIsNotAHash_IsABadRequest()
    {
        Start();

        using var get = await Client(SyncKey).GetAsync(new Uri("/notes/NOT-A-HASH", UriKind.Relative)).ConfigureAwait(false);
        using var put = await Put(SyncKey, "NOT-A-HASH", "x").ConfigureAwait(false);

        Assert.That(get.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(put.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task ANoteOverTheLimit_IsRefused_AndNothingIsKept()
    {
        Start();

        using var response = await Put(SyncKey, Sha, new string('x', (int)Ollo.Intake.NoteFiles.MaxNoteBytes + 1)).ConfigureAwait(false);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.RequestEntityTooLarge));
        Assert.That(File.Exists(Path.Combine(_root, "notes-in", Sha)), Is.False);
        Assert.That(Directory.Exists(Path.Combine(_root, "notes-in")) ? Directory.GetFiles(Path.Combine(_root, "notes-in")) : [], Is.Empty, "no part file is left");
    }

    [Test]
    public async Task ANote_IsServed_WhenTheDataFolderIsRelative()
    {
        Start(relative: true);
        await Offer("the note").ConfigureAwait(false);

        using var response = await Client(SyncKey).GetAsync(new Uri($"/notes/{Sha}", UriKind.Relative)).ConfigureAwait(false);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await response.Content.ReadAsStringAsync().ConfigureAwait(false), Is.EqualTo("the note"));
    }

    private WebApplicationFactory<Program> App => _app ?? throw new InvalidOperationException("Not started.");

    private async Task Offer(string text)
    {
        Directory.CreateDirectory(Path.Combine(_root, "notes"));
        await File.WriteAllTextAsync(Path.Combine(_root, "notes", Sha + ".md"), text).ConfigureAwait(false);
    }

    private HttpClient Client(string? key)
    {
        var client = App.CreateClient();
        if (key is not null)
            client.DefaultRequestHeaders.Add("X-Api-Key", key);
        return client;
    }

    private async Task<HttpResponseMessage> Put(string? key, string sha, string text)
    {
        using var content = new StringContent(text);
        return await Client(key).PutAsync(new Uri($"/notes-in/{sha}", UriKind.Relative), content).ConfigureAwait(false);
    }
}
