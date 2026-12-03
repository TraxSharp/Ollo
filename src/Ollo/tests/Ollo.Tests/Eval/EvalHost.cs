using System.Collections.Concurrent;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Ollo.Decisions;
using Trax.Core.Decisions;

namespace Ollo.Tests.Eval;

/// <summary>
/// The real host, configured as a Mac with LM Studio would be, against a real model server: the chat model, and the
/// model the decisions go to (the chat model itself, or a decision chat model). Live ticks are off (the evaluation runs
/// the checks itself); the decider the trains get is Ollo's own, tapped (<see cref="EvalTap"/>).
/// </summary>
public sealed class EvalHost : IAsyncDisposable
{
    private readonly string _root;
    private readonly WebApplicationFactory<Program> _app;

    /// <param name="url">The model server's OpenAI-compatible API.</param>
    /// <param name="chatModel">Ollo:Model.</param>
    /// <param name="decisionChatModel">Ollo:DecisionChatModel; null: the chat model answers the decisions.</param>
    public EvalHost(string url, string chatModel, string? decisionChatModel)
    {
        _root = Path.Combine(Path.GetTempPath(), "ollo-eval-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        var seen = Answers;
        _app = new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
            host.UseEnvironment("Production")
                .UseSetting("Ollo:DataRoot", _root)
                .UseSetting("Ollo:Keys:Sync", "eval-sync-key-0123456789abcdef0123456789")
                .UseSetting("Ollo:Keys:User", "eval-user-key-0123456789abcdef0123456789")
                .UseSetting("Ollo:ModelUrl", url)
                .UseSetting("Ollo:Model", chatModel)
                .UseSetting("Ollo:DecisionModel", "")
                .UseSetting("Ollo:DecisionChatModel", decisionChatModel ?? "")
                .UseSetting("Ollo:LiveTagEvery", "1.00:00:00")
                .UseSetting("Ollo:LiveGistEvery", "00:00:00")
                .UseSetting("Logging:LogLevel:Default", "Warning")
                .ConfigureServices(services => services.AddScoped<IDecider>(sp => new EvalTap(new BatchingDecider(Deciders.Model(sp)), seen)))
        );
    }

    /// <summary>Each check's answers (a <see cref="DecisionResult"/>), or why there were none (an exception), by check id.</summary>
    public ConcurrentDictionary<string, object> Answers { get; } = new(StringComparer.Ordinal);

    public IServiceProvider Services => _app.Services;

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync().ConfigureAwait(false);
        SqliteConnection.ClearAllPools();
        Directory.Delete(_root, recursive: true);
    }
}
