using Ollo.Audio;
using Ollo.Summaries;
using Ollo.Tests.Fakes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Ollo.Tests.IntegrationTests;

/// <summary>
/// The real host's model connections: a model URL outside this Mac and your own network stops the app at startup with
/// a plain reason, and both of its model clients (summaries, embeddings and LM Studio's API on one, decisions on the
/// other) refuse to connect to a public address.
/// </summary>
[TestFixture]
public class ModelNetworkTests
{
    private string _root = "";

    [SetUp]
    public void Root()
    {
        _root = Path.Combine(Path.GetTempPath(), "ollo-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    [TearDown]
    public void Stop() => Directory.Delete(_root, recursive: true);

    private WebApplicationFactory<Program> Host(string modelUrl) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
            host.UseEnvironment("Production")
                .UseSetting("Ollo:DataRoot", _root)
                .UseSetting("Ollo:ModelUrl", modelUrl)
                .ConfigureServices(services => services.Replace(ServiceDescriptor.Singleton<IToolRunner>(new FakeTools())))
        );

    [Test]
    public async Task APublicModelUrl_StopsTheAppAtStartup_SayingWhy()
    {
        var app = Host("http://8.8.8.8:1234/v1");
        await using (app.ConfigureAwait(false))
        {
            var refused = Assert.Throws<InvalidOperationException>(() => _ = app.Services);

            Assert.That(refused?.Message, Does.Contain("only on this Mac or your own network").And.Contain("8.8.8.8"));
        }
    }

    [TestCase(nameof(ModelClient), TestName = "The summaries' client refuses a public address")]
    [TestCase(Ollo.Decisions.Deciders.HttpClientName, TestName = "The decisions' client refuses a public address")]
    public async Task EveryModelClient_RefusesAPublicAddress(string client)
    {
        var app = Host("http://127.0.0.1:9/v1");
        await using (app.ConfigureAwait(false))
        {
            using var http = app.Services.GetRequiredService<IHttpClientFactory>().CreateClient(client);

            var refused = await Refused(() => http.GetAsync(new Uri("http://8.8.8.8:9/v1/models"))).ConfigureAwait(false);

            Assert.That(refused.ToString(), Does.Contain("only on this Mac or your own network"));
        }
    }

    /// <summary>Runs <paramref name="call"/> and returns the refusal it fails with.</summary>
    private static async Task<HttpRequestException> Refused(Func<Task> call)
    {
        try
        {
            await call().ConfigureAwait(false);
        }
        catch (HttpRequestException e)
        {
            return e;
        }
        throw new AssertionException("The connection was not refused.");
    }
}
