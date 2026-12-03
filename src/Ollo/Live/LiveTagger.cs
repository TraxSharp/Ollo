using System.Threading.Channels;
using Ollo.Audio;
using Ollo.Catalog;
using Ollo.Cloud;
using Ollo.Decisions;
using Ollo.Live.Agenda;
using Ollo.Machines;
using Ollo.Trains.Live.CatchUp;
using Ollo.Trains.Live.Gist;
using Microsoft.Extensions.Options;
using Trax.Mediator.Services.TrainBus;

namespace Ollo.Live;

/// <summary>
/// Reads each live session as it grows: every <see cref="OlloOptions.LiveTagEvery"/>, the newest lines go to
/// <see cref="LiveChecks"/> (TagLive, and the live agenda's checks, on the decision model); every
/// <see cref="OlloOptions.LiveGistEvery"/>, the whole session goes to <see cref="LiveGistTrain"/> (chat model); and a
/// "Catch me up" asked for goes to <see cref="CatchUpTrain"/> (chat model) as soon as the model is free.
/// </summary>
/// <remarks>
/// Waits while a summary holds the model link: with one model server and one card, asking now would swap the summary's
/// model out from under it. The live checks don't wait when they go to a decision chat model of their own
/// (<see cref="OlloOptions.DecisionChatModel"/>), loaded beside the chat model, which asking it doesn't swap out; the
/// gist and "Catch me up" still do. One thing at a time goes to the model server from here. A train that fails is
/// logged and tried again next time; live text never depends on it.
/// <para>With the opt-in cloud model on, a recording outside a Keep-local project goes to the cloud model instead, and
/// doesn't wait for the local link. A Keep-local recording's checks wait for the local model, and are never sent to the
/// cloud (<see cref="RouteScope"/> around each session's requests).</para>
/// </remarks>
public sealed class LiveTagger(
    LiveSessions sessions,
    LiveChecks checks,
    IServiceScopeFactory scopes,
    CloudStatus cloud,
    TimeProvider clock,
    IOptions<OlloOptions> options,
    ILogger<LiveTagger> log
)
    : BackgroundService
{
    private const int NewLines = 3;

    /// <summary>How long a catch-up waits for the model before it asks again.</summary>
    private static readonly TimeSpan Retry = TimeSpan.FromSeconds(5);

    private readonly SemaphoreSlim _model = new(1, 1);
    private readonly Channel<string> _catchUps = Channel.CreateUnbounded<string>(new() { SingleReader = true });

    /// <summary>Asks for a recap of a session's lines from <paramref name="from"/> to its newest; false when one is still pending.</summary>
    public bool CatchUp(LiveSession session, double from)
    {
        var lines = session.Since(0);
        var to = lines.Count == 0 ? 0 : lines.Max(l => l.End);
        if (!session.Agenda.AskCatchUp(Math.Max(0, Math.Min(from, to)), to))
            return false;
        _catchUps.Writer.TryWrite(session.Id);
        return true;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var recaps = Recaps(stoppingToken);
        using var timer = new PeriodicTimer(options.Value.LiveTagEvery);
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
        {
            try
            {
                await Tick(stoppingToken).ConfigureAwait(false);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                log.LogWarning(e, "Live tagging failed; trying again next time");
            }
        }
        await recaps.ConfigureAwait(false);
    }

    private async Task Tick(CancellationToken ct)
    {
        var open = sessions.All.Where(s => s.LineCount >= s.Tagged + NewLines || Due(s)).ToList();
        if (open.Count == 0)
            return;
        await _model.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            using var scope = scopes.CreateScope();
            var bus = scope.ServiceProvider.GetRequiredService<ITrainBus>();
            var corrector = await scope.ServiceProvider.GetRequiredService<MeetingCatalog>().Corrector(ct).ConfigureAwait(false);
            // The local model's link decides what a local recording may ask now; a cloud one asks while the cloud answers.
            var (localCheck, localGist) = Asks(await Link(ct).ConfigureAwait(false), Deciders.AsksBesideTheChatModel(options.Value));
            foreach (var session in open)
            {
                var (route, project) = await Route(session, ct).ConfigureAwait(false);
                var (check, gist) = route == ModelRoute.Cloud ? (cloud.Connected, cloud.Connected) : (localCheck, localGist);
                if (!check && !gist)
                    continue;
                using var routed = RouteScope.Use(route);
                var lines = session.Since(0).Select(l => l with { Text = corrector.Fix(l.Text) }).ToList();
                if (check && lines.Count >= session.Tagged + NewLines)
                    await checks.Tick(session, lines, project, ct).ConfigureAwait(false);
                if (gist && Due(session))
                    await Gist(bus, session, lines, ct).ConfigureAwait(false);
            }
        }
        finally
        {
            _model.Release();
        }
    }

    /// <summary>
    /// Where this recording's requests go (the cloud model only when its project doesn't keep it local), and the project
    /// that was decided for: the live checks use that project's memory only (<see cref="LiveChecks.Tick"/>).
    /// </summary>
    private async Task<(ModelRoute Route, string? Project)> Route(LiveSession session, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var catalog = scope.ServiceProvider.GetRequiredService<MeetingCatalog>();
        var project = session.Agenda.ProjectKey;
        return (scope.ServiceProvider.GetRequiredService<ModelPlace>().RouteFor(await catalog.KeepsLocal(project, ct).ConfigureAwait(false)), project);
    }

    /// <summary>Whether this recording's model answers now: the cloud model's last check, or the local link free of a summary.</summary>
    private async Task<bool> Available(LiveSession session, CancellationToken ct) =>
        (await Route(session, ct).ConfigureAwait(false)).Route == ModelRoute.Cloud ? cloud.Connected : await Available(ct).ConfigureAwait(false);

    /// <summary>
    /// What a tick may ask, given the model link's state: the gist (chat model) only while the link is Available; the
    /// checks then too, and, when they go to a decision chat model of their own (<paramref name="beside"/>), also while a
    /// summary holds the link (Busy: the model server is up, and asking doesn't swap the chat model out).
    /// </summary>
    internal static (bool Checks, bool Gist) Asks(string? link, bool beside)
    {
        var available = string.Equals(link, nameof(ModelLinkState.Available), StringComparison.Ordinal);
        var busy = string.Equals(link, nameof(ModelLinkState.Busy), StringComparison.Ordinal);
        return (available || (beside && busy), available);
    }

    private async Task<string?> Link(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<MeetingCatalog>().StateOfModelLink(ct).ConfigureAwait(false);
    }

    private async Task<bool> Available(CancellationToken ct) =>
        string.Equals(await Link(ct).ConfigureAwait(false), nameof(ModelLinkState.Available), StringComparison.Ordinal);

    private bool Due(LiveSession s) =>
        options.Value.LiveGistEvery > TimeSpan.Zero && s.LineCount >= s.GistLines + 5 && sessions.Now - s.GistAt >= options.Value.LiveGistEvery;

    private async Task Gist(ITrainBus bus, LiveSession session, IReadOnlyList<LiveLine> lines, CancellationToken ct)
    {
        session.GistLines = lines.Count;
        session.GistAt = sessions.Now;
        var text = LiveChecks.Text(lines);
        var gist = await bus.RunAsync<LiveGist>(new LiveSoFar { Lines = text.Length > 60_000 ? text[^60_000..] : text }, ct).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(gist.Gist))
            session.SetGist(gist.Gist.Trim());
    }

    /// <summary>Each catch-up asked for, as soon as the model is free; a session gone meanwhile is skipped.</summary>
    private async Task Recaps(CancellationToken ct)
    {
        try
        {
            await foreach (var id in _catchUps.Reader.ReadAllAsync(ct).ConfigureAwait(false))
                if (sessions.Find(id) is { } session)
                    await Recap(session, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Stopping.
        }
    }

    private async Task Recap(LiveSession session, CancellationToken ct)
    {
        while (!await Available(session, ct).ConfigureAwait(false))
        {
            if (session.Agenda.CatchUp is { Pending: true } waiting)
                session.Agenda.CatchUp = waiting with { Problem = "WAITING_FOR_MODEL" };
            await Task.Delay(Retry, clock, ct).ConfigureAwait(false);
            if (sessions.Find(session.Id) is null)
                return;
        }
        if (session.Agenda.CatchUp is not { Pending: true } asked)
            return;
        await _model.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            using var routed = RouteScope.Use((await Route(session, ct).ConfigureAwait(false)).Route);
            var (recap, problem) = await Ask(session, asked, ct).ConfigureAwait(false);
            session.Agenda.CatchUp = asked with { Pending = false, Recap = recap, Problem = problem };
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            log.LogWarning(e, "A live catch-up failed");
            session.Agenda.CatchUp = asked with { Pending = false, Problem = "FAILED" };
        }
        finally
        {
            _model.Release();
        }
    }

    /// <summary>The recap of the lines between the catch-up's from and to, or why there is none.</summary>
    private async Task<(string? Recap, string? Problem)> Ask(LiveSession session, LiveCatchUp asked, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var corrector = await scope.ServiceProvider.GetRequiredService<MeetingCatalog>().Corrector(ct).ConfigureAwait(false);
        var lines = session.Since(0).Where(l => l.End > asked.From && l.Start <= asked.To).Select(l => l with { Text = corrector.Fix(l.Text) }).ToList();
        if (lines.Count == 0)
            return (null, "NOTHING_SAID");
        var text = LiveChecks.Text(lines);
        var recap = await scope.ServiceProvider.GetRequiredService<ITrainBus>()
            .RunAsync<CatchUpRecap>(new CatchUpAsk { Lines = text.Length > 60_000 ? text[^60_000..] : text }, ct)
            .ConfigureAwait(false);
        return string.IsNullOrWhiteSpace(recap.Recap) ? (null, "FAILED") : (recap.Recap.Trim(), null);
    }

    public override void Dispose()
    {
        _model.Dispose();
        base.Dispose();
    }
}
