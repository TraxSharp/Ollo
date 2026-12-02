namespace Ollo.History;

/// <summary>
/// Clears what older versions kept of meetings' words (<see cref="RunContent"/>) as the app starts, before the first
/// export does it again. A failure is logged and the app starts anyway: the next export tries again.
/// </summary>
public sealed class ForgetOnStart(IServiceScopeFactory scopes, ILogger<ForgetOnStart> log) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            var scope = scopes.CreateAsyncScope();
            await using (scope.ConfigureAwait(false))
                await scope.ServiceProvider.GetRequiredService<RunContent>().Forget(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            log.LogWarning(e, "Clearing meeting content from the run history failed; the next export tries again");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
