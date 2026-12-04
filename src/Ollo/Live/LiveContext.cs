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
/// you in the sources (<see cref="ContextSources.Brief"/>) for the agenda's "Waiting on you". Each card also shows what
/// earlier meetings said about it (<see cref="LivePast"/>, read on this Mac).
/// </summary>
/// <remarks>
/// Only with the agenda on and a source set up. A recording in a Keep-local project is never looked up: nothing about
/// it leaves this Mac, not even a reference, and nothing waiting on you is asked for; its cards show only their past
/// (<see cref="AgendaKinds.Local"/>). Only the reference goes to a source, never the lines.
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
        if (briefing.Count == 0 && due.Count == 0 && !sessions.All.Any(Preparing))
            return;
        using var scope = scopes.CreateScope();
        var catalog = scope.ServiceProvider.GetRequiredService<MeetingCatalog>();
        foreach (var session in briefing)
            await Brief(session.Agenda, sources, project => catalog.KeepsLocal(project, ct), ct).ConfigureAwait(false);
        foreach (var session in sessions.All.Where(Preparing).ToList())
        {
            await Past(session.Agenda, scope.ServiceProvider.GetRequiredService<LivePast>(), ct).ConfigureAwait(false);
            await Prepare(session.Agenda, sources, project => catalog.KeepsLocal(project, ct), ct).ConfigureAwait(false);
        }
        if (due.Count == 0)
            return;
        var names = await sources.Names(ct).ConfigureAwait(false);
        var corrector = await catalog.Corrector(ct).ConfigureAwait(false);
        foreach (var session in due)
        {
            var lines = session.Since(0);
            var from = session.ContextRead;
            session.ContextRead = lines.Count;
            var local = await catalog.KeepsLocal(session.Agenda.ProjectKey, ct).ConfigureAwait(false);
            await Past(session.Agenda, scope.ServiceProvider.GetRequiredService<LivePast>(), ct).ConfigureAwait(false);
            var text = string.Join(' ', lines.Skip(Math.Max(0, from - Overlap)).Select(l => corrector.Fix(l.Text)));
            var at = lines[Math.Min(from, lines.Count - 1)].Start;
            var (found, focus) = ContextSpotter.Spot(text, names, session.ContextFocus);
            session.ContextFocus = focus;
            foreach (var spotted in found)
                if (local)
                    AddLocal(session.Agenda, spotted.Ref, spotted.Said, at);
                else if (session.Agenda.SuggestedFor(spotted.Ref.Key) is { } suggested)
                    await Confirm(session.Agenda, sources, suggested, spotted.Ref, ct).ConfigureAwait(false); // named after all
                else
                    await Add(session.Agenda, sources, spotted.Ref, spotted.Said, at, ct).ConfigureAwait(false);
            // What waits on you is never read for a Keep-local recording, so there is nothing to mean there.
            if (!local)
                foreach (var meant in ContextByMeaning.Match(text, session.Agenda.Unnamed()).Take(MostSuggested))
                    Suggest(session.Agenda, meant, text, at);
        }
    }

    /// <summary>The most cards suggested from one round of new lines.</summary>
    public const int MostSuggested = 2;

    /// <summary>
    /// Puts up a card for something waiting on you that the lines seem to mean without naming it, as a suggestion:
    /// its title from what waits on you, nothing looked up until you confirm it (<see cref="Confirm"/>).
    /// </summary>
    internal static string? Suggest(LiveAgenda agenda, BriefItem meant, string said, double? at)
    {
        if (meant.Ref is not { } target || agenda.ShowsRef(target.Key))
            return null;
        return agenda.Add(new AgendaEntry
        {
            Id = "", Kind = AgendaKinds.Context, Text = target.ToString(), Now = said.Length > 200 ? said[..199] + "…" : said, At = at, Status = AgendaKinds.Suggested,
            Probability = 1, Ref = target.Key,
            Card = new ContextCard { Ref = target.ToString(), Repository = target.Repository, Number = target.Number, Title = meant.Title, Url = meant.Url, Facets = [] },
        });
    }

    /// <summary>Confirms a suggested card and looks it up; false when the item isn't a suggestion.</summary>
    internal static async Task<bool> Confirm(LiveAgenda agenda, ContextSources sources, string id, ContextRef target, CancellationToken ct)
    {
        if (!agenda.Confirm(id))
            return false;
        await Fill(agenda, sources, id, target, fresh: false, ct).ConfigureAwait(false);
        return true;
    }

    private static bool Preparing(LiveSession s) => s.Agenda.On && s.Agenda.PreparedToRead() is not null;

    /// <summary>The most things waiting on you that go into the meeting so far, each with its card.</summary>
    public const int MostPrepared = 4;

    /// <summary>
    /// What waits on you about the meeting's repositories (those its project's earlier meetings named), with each one's
    /// card, for the meeting so far: what the meeting is probably about before anyone speaks. Only references the
    /// sources gave are looked up; nothing of a Keep-local project's (its brief isn't read at all).
    /// </summary>
    internal static async Task Prepare(LiveAgenda agenda, ContextSources sources, Func<string?, Task<bool>> keepsLocal, CancellationToken ct)
    {
        if (agenda.PreparedToRead() is not var (project, items))
            return;
        if (await keepsLocal(project).ConfigureAwait(false))
        {
            agenda.SetPrepared(project, []);
            return;
        }
        var repositories = agenda.ProjectRepositories();
        var chosen = items.Where(i => i.Ref is { } r && repositories.Contains(r.Repository)).Take(MostPrepared).ToList();
        var prepared = new List<PreparedItem>();
        foreach (var item in chosen)
        {
            ContextCard? card = null;
            if (item.Ref is { } target)
                card = await sources.Look(target, ct).ConfigureAwait(false);
            prepared.Add(new PreparedItem(item, card));
        }
        agenda.SetPrepared(project, prepared);
    }

    /// <summary>Reads what earlier meetings said, once a recording (and again when it's filed elsewhere); a failure leaves the cards without it.</summary>
    private async Task Past(LiveAgenda agenda, LivePast past, CancellationToken ct)
    {
        if (agenda.PastToRead() is not (true, var project))
            return;
        try
        {
            agenda.SetPast(project, await past.Load(project, ct).ConfigureAwait(false));
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            log.LogWarning(e, "Reading what earlier meetings said failed; the cards go without it");
            agenda.SetPast(project, new Dictionary<string, IReadOnlyList<PastMeeting>>(StringComparer.Ordinal));
        }
    }

    /// <summary>
    /// Puts a reference on the agenda unless it's there (or was dismissed), without asking any source: for a recording
    /// whose project keeps its meetings on this Mac. Its card shows only what earlier meetings said.
    /// </summary>
    internal static string? AddLocal(LiveAgenda agenda, ContextRef target, string said, double? at) =>
        agenda.ShowsRef(target.Key)
            ? null
            : agenda.Add(new AgendaEntry
            {
                Id = "", Kind = AgendaKinds.Context, Text = target.ToString(), Now = said, At = at, Status = AgendaKinds.Local, Probability = 1, Ref = target.Key,
            });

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
