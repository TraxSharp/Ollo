using Microsoft.Extensions.Options;
using Ollo.Audio;
using Ollo.Context.GitHub;
using Ollo.Context.Jira;
using Ollo.Context.Servers;
using Ollo.Live;

namespace Ollo.Context;

/// <summary>
/// The context sources and what reads live meetings for them: GitHub, Jira, then one <see cref="ContextServer"/> per address in
/// <see cref="ContextOptions.Servers"/> (<see cref="ContextServerList"/>). A new kind of source is one more line here.
/// </summary>
public static class ContextSetup
{
    public static IServiceCollection AddContextSources(this IServiceCollection services)
    {
        services.AddSingleton<IContextSource>(s => new GitHubSource(s.GetRequiredService<IOptions<OlloOptions>>().Value.Context.GitHub));
        services.AddSingleton<IContextSource>(s => new JiraSource(s.GetRequiredService<IOptions<OlloOptions>>().Value.Context.Jira));
        services.AddSingleton(s =>
        {
            var options = s.GetRequiredService<IOptions<OlloOptions>>().Value;
            return new ContextServerList(options.Context.Servers, options.DataRoot, s.GetService<TimeProvider>() ?? TimeProvider.System, s.GetRequiredService<ILoggerFactory>());
        });
        services.AddSingleton<ContextSources>();
        services.AddSingleton<LiveContext>();
        services.AddHostedService(s => s.GetRequiredService<LiveContext>());
        return services;
    }
}
