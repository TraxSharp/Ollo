using Ollo.Audio;
using Ollo.Summaries;
using Microsoft.Extensions.Options;
using Trax.Core.Decisions;
using Trax.Effect.Decisions.SystemOne;

namespace Ollo.Decisions;

/// <summary>
/// The decider every train asks: Nimble (or another System One model) on the model server when
/// <see cref="OlloOptions.DecisionModel"/> is set, else the chat model.
/// </summary>
/// <remarks>
/// <para>Trax's <c>AddNimbleDecider</c> builds its own HTTP client, and refuses plain HTTP to anything but loopback.
/// On a server the model server is reached through a Unix socket (<see cref="OlloOptions.ModelSocket"/>), so the
/// decider is built here around the same socket handler, at <c>http://localhost/...</c>: the request never leaves the
/// pod's socket, which goes to the host's loopback.</para>
/// <para>No cascade to the chat model: with one model on the card at a time, every escalated question would swap the
/// models twice. An unsure answer takes the train's Unsure or Otherwise track instead.</para>
/// </remarks>
public static class Deciders
{
    public const string HttpClientName = "decisions";

    /// <summary>The model's System One endpoint, or null when it cannot be reached under Trax's rule (HTTPS, or loopback).</summary>
    public static Uri? SystemOneEndpoint(OlloOptions o)
    {
        var url = new Uri($"{o.ModelUrl.TrimEnd('/')}/systemone");
        if (!string.IsNullOrEmpty(o.ModelSocket))
            return new UriBuilder(url) { Host = "localhost", Port = -1 }.Uri;
        return url.IsLoopback || string.Equals(url.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal) ? url : null;
    }

    public static IServiceCollection AddOlloDeciders(this IServiceCollection services)
    {
        services.AddHttpClient(HttpClientName, http => http.Timeout = Timeout.InfiniteTimeSpan)
            .ConfigurePrimaryHttpMessageHandler(sp =>
            {
                var handler = (SocketsHttpHandler)ModelClient.Handler(sp.GetRequiredService<IOptions<OlloOptions>>().Value);
                handler.AllowAutoRedirect = false;
                return handler;
            });
        services.AddSingleton(sp => Nimble(sp.GetRequiredService<IOptions<OlloOptions>>().Value, sp));
        services.AddScoped<ChatModelDecider>();
        services.AddScoped<IDecider>(sp =>
            sp.GetRequiredService<NimbleSlot>().Decider is { } nimble ? nimble : sp.GetRequiredService<ChatModelDecider>()
        );
        return services;
    }

    private static NimbleSlot Nimble(OlloOptions o, IServiceProvider services)
    {
        if (string.IsNullOrWhiteSpace(o.DecisionModel) || SystemOneEndpoint(o) is not { } endpoint)
            return new NimbleSlot(Decider: null);
        var settings = new SystemOneOptions
        {
            Endpoint = endpoint,
            Model = o.DecisionModel,
            ApiKey = o.ModelApiKey,
            // One slot on the model server; the first question after a swap waits for the model to load.
            MaxConcurrentRequests = 1,
            AttemptTimeout = TimeSpan.FromMinutes(2),
            MaxAttempts = 2,
            MaxOptions = 26,
        };
        var http = services.GetRequiredService<IHttpClientFactory>().CreateClient(HttpClientName);
        return new NimbleSlot(new SystemOneDecider(settings, http, timeProvider: services.GetService<TimeProvider>() ?? TimeProvider.System));
    }
}
