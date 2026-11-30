using Ollo.Audio;
using Ollo.Catalog;
using Ollo.Machines;
using Ollo.Trains.Live.Gist;
using Ollo.Trains.Live.Tag;
using Microsoft.Extensions.Options;
using Trax.Mediator.Services.TrainBus;

namespace Ollo.Live;

/// <summary>
/// Reads each live session as it grows: every <see cref="OlloOptions.LiveTagEvery"/>, the newest lines go to
/// <see cref="TagLiveTrain"/> (decision model) and the moments it is sure of become flags; every
/// <see cref="OlloOptions.LiveGistEvery"/>, the whole session goes to <see cref="LiveGistTrain"/> (chat model).
/// </summary>
/// <remarks>
/// Waits while a summary holds the model link: with one model server and one card, asking now would swap the summary's
/// model out from under it. A train that fails is logged and tried again next time; live text never depends on it.
/// </remarks>
public sealed class LiveTagger(LiveSessions sessions, IServiceScopeFactory scopes, IOptions<OlloOptions> options, ILogger<LiveTagger> log)
    : BackgroundService
{
    private const int NewLines = 3;
    private const int Context = 6;
    private const double Flag = 0.5;
    private const double Strong = 0.85;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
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
    }

    private async Task Tick(CancellationToken ct)
    {
        var open = sessions.All.Where(s => s.LineCount >= s.Tagged + NewLines || Due(s)).ToList();
        if (open.Count == 0)
            return;
        using var scope = scopes.CreateScope();
        var link = await scope.ServiceProvider.GetRequiredService<MeetingCatalog>().StateOfModelLink(ct).ConfigureAwait(false);
        if (!string.Equals(link, nameof(ModelLinkState.Available), StringComparison.Ordinal))
            return;
        var bus = scope.ServiceProvider.GetRequiredService<ITrainBus>();
        var corrector = await scope.ServiceProvider.GetRequiredService<MeetingCatalog>().Corrector(ct).ConfigureAwait(false);
        foreach (var session in open)
        {
            var lines = session.Since(0).Select(l => l with { Text = corrector.Fix(l.Text) }).ToList();
            if (lines.Count >= session.Tagged + NewLines)
                await Tag(bus, session, lines, ct).ConfigureAwait(false);
            if (Due(session))
                await Gist(bus, session, lines, ct).ConfigureAwait(false);
        }
    }

    private static async Task Tag(ITrainBus bus, LiveSession session, IReadOnlyList<LiveLine> lines, CancellationToken ct)
    {
        var last = lines.Skip(session.Tagged).ToList();
        var before = lines.Take(session.Tagged).TakeLast(Context);
        session.Tagged = lines.Count;
        var window = new LiveWindow { Before = Text(before), LastLines = Text(last) };
        var tags = await bus.RunAsync<LiveTags>(window, ct).ConfigureAwait(false);
        var at = last[0].Start;
        var text = string.Join(' ', last.Select(l => l.Text));
        text = text.Length > 300 ? text[..300] + "…" : text;
        foreach (var (kind, p) in new[] { ("decision", tags.Decision), ("action", tags.Action), ("question", tags.Question) })
            if (p >= Flag)
                session.Flag(kind, at, text, p, strong: p >= Strong);
    }

    private bool Due(LiveSession s) =>
        options.Value.LiveGistEvery > TimeSpan.Zero && s.LineCount >= s.GistLines + 5 && sessions.Now - s.GistAt >= options.Value.LiveGistEvery;

    private async Task Gist(ITrainBus bus, LiveSession session, IReadOnlyList<LiveLine> lines, CancellationToken ct)
    {
        session.GistLines = lines.Count;
        session.GistAt = sessions.Now;
        var text = Text(lines);
        var gist = await bus.RunAsync<LiveGist>(new LiveSoFar { Lines = text.Length > 60_000 ? text[^60_000..] : text }, ct).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(gist.Gist))
            session.SetGist(gist.Gist.Trim());
    }

    private static string Text(IEnumerable<LiveLine> lines) =>
        string.Join('\n', lines.Select(l => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"[{(int)l.Start / 60}:{(int)l.Start % 60:00}] {l.Speaker}: {l.Text}")));
}
