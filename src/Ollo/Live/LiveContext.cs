using Microsoft.Extensions.Options;
using Ollo.Audio;
using Ollo.Catalog;
using Ollo.Context;
using Ollo.Live.Agenda;

namespace Ollo.Live;

/// <summary>
/// Reads each live session's newest lines for the issues and pull requests it names (<see cref="ContextSpotter"/>, no
/// model) every <see cref="OlloOptions.LiveContextEvery"/>, and puts each on the agenda once, as a <c>context</c> item
/// whose card the context sources fill in (<see cref="ContextSources"/>). It doesn't wait for the model: a card is up
/// seconds after it's said, whatever the model is doing. At the start, before anyone speaks, it also reads what waits on
/// you in the sources (<see cref="ContextSources.Brief"/>) for the agenda's "Waiting on you".
/// </summary>
/// <remarks>
/// Only with the agenda on and a source set up. A recording in a Keep-local project is never looked up: nothing about
/// it leaves this Mac, not even a reference, and nothing waiting on you is asked for. Only the reference goes to a
/// source, never the lines.
/// </remarks>
public sealed class LiveContext(
    LiveSessions sessions,
    ContextSources sources,
    IServiceScopeFactory scopes,
    IOptions<OlloOptions> options,
    ILogger<LiveContext> log
) : BackgroundService
{
    /// <summary>The line before the newest ones is read with them, for "…PR 238 in" | "WidgetShop".</summary>
    private const int Overlap = 1;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.Value.LiveContextEvery);
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
        {
            try
            {
                await Tick(stoppingToken).ConfigureAwait(false);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                log.LogWarning(e, "Reading live lines for issues and pull requests failed; trying again next time");
            }
        }
    }

    internal async Task Tick(CancellationToken ct)
    {
        if (!sources.Any)
            return;
        var briefing = sessions.All.Where(s => s.Agenda.On && s.Agenda.WaitingToRead().Due).ToList();
        var due = sessions.All.Where(s => s.Agenda.On && s.LineCount > s.ContextRead).ToList();
        if (briefing.Count == 0 && due.Count == 0)
            return;
        using var scope = scopes.CreateScope();
        var catalog = scope.ServiceProvider.GetRequiredService<MeetingCatalog>();
        foreach (var session in briefing)
            await Brief(session.Agenda, sources, project => catalog.KeepsLocal(project, ct), ct).ConfigureAwait(false);
        if (due.Count == 0)
            return;
        var names = await sources.Names(ct).ConfigureAwait(false);
        var corrector = await catalog.Corrector(ct).ConfigureAwait(false);
        foreach (var session in due)
        {
            var lines = session.Since(0);
            var from = session.ContextRead;
            session.ContextRead = lines.Count;
            if (await catalog.KeepsLocal(session.Agenda.ProjectKey, ct).ConfigureAwait(false))
                continue;
            var text = string.Join(' ', lines.Skip(Math.Max(0, from - Overlap)).Select(l => corrector.Fix(l.Text)));
            var at = lines[Math.Min(from, lines.Count - 1)].Start;
            var (found, focus) = ContextSpotter.Spot(text, names, session.ContextFocus);
            session.ContextFocus = focus;
            foreach (var spotted in found)
                await Add(session.Agenda, sources, spotted.Ref, spotted.Said, at, ct).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Reads what waits on you for the agenda, unless its project keeps its meetings local (then nothing is asked, and
    /// nothing shown).
    /// </summary>
    internal static async Task Brief(LiveAgenda agenda, ContextSources sources, Func<string?, Task<bool>> keepsLocal, CancellationToken ct)
    {
        var (due, project) = agenda.WaitingToRead();
        if (!due)
            return;
        if (await keepsLocal(project).ConfigureAwait(false))
        {
            agenda.SetWaiting(project, brief: null);
            return;
        }
        agenda.SetWaiting(project, await sources.Brief(BriefAsk.Everything, ct).ConfigureAwait(false));
    }

    /// <summary>Puts a reference on the agenda unless it's there (or was dismissed), and fills its card in.</summary>
    internal static async Task<string?> Add(LiveAgenda agenda, ContextSources sources, ContextRef target, string said, double? at, CancellationToken ct)
    {
        if (agenda.ShowsRef(target.Key))
            return null;
        var id = agenda.Add(new AgendaEntry
        {
            Id = "", Kind = AgendaKinds.Context, Text = target.ToString(), Now = said, At = at, Status = AgendaKinds.Looking, Probability = 1, Ref = target.Key,
        });
        await Fill(agenda, sources, id, target, fresh: false, ct).ConfigureAwait(false);
        return id;
    }

    /// <summary>Asks the sources about an item's reference again, and shows what they say.</summary>
    internal static async Task Fill(LiveAgenda agenda, ContextSources sources, string id, ContextRef target, bool fresh, CancellationToken ct)
    {
        var card = await sources.Look(target, ct, fresh).ConfigureAwait(false);
        agenda.Change(id, e =>
        {
            e.Card = card;
            e.Status = card.Found ? AgendaKinds.Found : AgendaKinds.Missing;
        });
    }
}
