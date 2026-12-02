using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Ollo.Audio;
using Ollo.Cloud;
using Ollo.Summaries;
using Ollo.Tests.Fakes;

namespace Ollo.PageTests.Support;

/// <summary>
/// The real host on a loopback port of its own, for one scenario: a fresh data root, the fake speech tools and the fake
/// model (which answers every meeting type's sections), and the keys. The page is served from its wwwroot, built there
/// first (ops/test/page-tests.sh). Nothing in the host is changed for the page: it signs in the way it always does.
/// </summary>
public sealed class PageHost : IAsyncDisposable
{
    /// <summary>40 letters and digits, as the page and the Mac app expect a key to look.</summary>
    public const string UserKey = "PageScenarioUserKey000000000000000000000";

    public const string SyncKey = "PageScenarioSyncKey111111111111111111111";

    /// <summary>The cloud model's API key in a @cloud scenario: the page must never show it.</summary>
    public const string CloudKey = "sk-page-SECRET-7c1e9a3f5b2d4e6a8c0f1b3d5e7a9c1e";

    private readonly WebApplicationFactory<Program> _app;

    private PageHost(string root, FakeModel model, FakeCloud? cloud, FakeTools tools, WebApplicationFactory<Program> app, Uri address)
    {
        Root = root;
        Model = model;
        Cloud = cloud;
        Tools = tools;
        _app = app;
        Address = address;
    }

    /// <summary>The data root: meetings.db, transcripts, summaries and notes.</summary>
    public string Root { get; }

    public FakeModel Model { get; }

    /// <summary>The cloud provider (Anthropic's API), in a @cloud scenario: the cloud model is on, agreed to and has its key.</summary>
    public FakeCloud? Cloud { get; }

    public FakeTools Tools { get; }

    /// <summary>Where the page is: http://127.0.0.1:&lt;port&gt;/.</summary>
    public Uri Address { get; }

    public IServiceProvider Services => _app.Services;

    public static PageHost Start(bool cloud = false)
    {
        var root = Path.Combine(Path.GetTempPath(), "ollo-page-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var model = new FakeModel { SectionsFromPrompt = true };
        var tools = new FakeTools();
        var provider = cloud ? new FakeCloud(anthropic: true) { Key = CloudKey } : null;
        if (provider is not null)
            provider.Model.SectionsFromPrompt = true;
        var app = new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
            (provider is null ? host : host.UseSetting("Ollo:Cloud:Provider", "anthropic").UseSetting("Ollo:Cloud:Consent", "2026-12-02").UseSetting("Ollo:Cloud:ApiKey", CloudKey))
                .UseEnvironment("Production")
                .UseSetting("Ollo:DataRoot", root)
                .UseSetting("Ollo:Keys:Sync", SyncKey)
                .UseSetting("Ollo:Keys:User", UserKey)
                .UseSetting("Ollo:DecisionModel", FakeModel.DecisionModel)
                .UseSetting("Ollo:ModelIdleMinutes", "0")
                // The live checks every second rather than every 20, so the live agenda's scenarios don't wait.
                .UseSetting("Ollo:LiveTagEvery", "00:00:01")
                .ConfigureServices(services =>
                {
                    services.Replace(ServiceDescriptor.Singleton<IToolRunner>(tools));
                    services.AddHttpClient<ModelClient>().ConfigurePrimaryHttpMessageHandler(() => model).SetHandlerLifetime(Timeout.InfiniteTimeSpan);
                    services.AddHttpClient(Ollo.Decisions.Deciders.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => model).SetHandlerLifetime(Timeout.InfiniteTimeSpan);
                    if (provider is not null)
                        services.AddHttpClient<CloudModel>().ConfigurePrimaryHttpMessageHandler(() => provider).SetHandlerLifetime(Timeout.InfiniteTimeSpan);
                })
        );
        // A real socket, so a real browser can reach it: Kestrel on a free loopback port.
        app.UseKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, 0));
        app.StartServer();
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()?.Addresses.FirstOrDefault()
            ?? throw new InvalidOperationException("Kestrel didn't say where it listens.");
        return new PageHost(root, model, provider, tools, app, new Uri(address.Replace("[::]", "127.0.0.1", StringComparison.Ordinal) + "/"));
    }

    /// <summary>A client for the host's own routes, with the user key or none.</summary>
    public HttpClient Client(string? key = UserKey)
    {
        var client = new HttpClient { BaseAddress = Address };
        if (key is not null)
            client.DefaultRequestHeaders.Add("X-Api-Key", key);
        return client;
    }

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync().ConfigureAwait(false);
        Model.Dispose();
        Cloud?.Dispose();
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
            // A file still held as the host stopped: the temp folder's own cleanup takes it.
        }
    }
}
