using System.Collections.Concurrent;
using Microsoft.Extensions.Options;
using Ollo.Audio;
using Ollo.Context.Servers;

namespace Ollo.Context;

/// <summary>
/// Every context source, as one: the repositories any of them knows (<see cref="Names"/>, read every
/// <see cref="NamesFor"/>), and one card per reference with each configured source's facet side by side
/// (<see cref="Look"/>, kept <see cref="CardsFor"/> so a reference said twice is read once), and what waits on you in
/// every one that gives briefs (<see cref="Brief"/>, kept <see cref="BriefFor"/>). A source that fails is logged and
/// shown as failed; the others still answer. The sources are the ones registered (GitHub first), then the context
/// servers (<see cref="ContextServerList"/>).
/// </summary>
public sealed class ContextSources(IEnumerable<IContextSource> sources, IOptions<OlloOptions> options, TimeProvider clock, ILogger<ContextSources> log, ContextServerList? servers = null)
{
    public static readonly TimeSpan NamesFor = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan CardsFor = TimeSpan.FromMinutes(2);
    public static readonly TimeSpan BriefFor = TimeSpan.FromMinutes(2);

    private readonly IReadOnlyList<IContextSource> _sources = [.. sources.Concat(servers?.Servers ?? []).DistinctBy(s => s.Key, StringComparer.Ordinal)];
    private readonly SemaphoreSlim _reading = new(1, 1);
    private readonly ConcurrentDictionary<string, (ContextCard Card, DateTimeOffset At)> _cards = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, (ContextBrief Brief, DateTimeOffset At)> _briefs = new(StringComparer.Ordinal);
    private (RepositoryNames Names, DateTimeOffset At, string Configured)? _names;

    public IReadOnlyList<IContextSource> All => _sources;

    /// <summary>Whether any source is set up: with none, a meeting is never read for references.</summary>
    public bool Any => _sources.Any(s => s.Configured);

    public IContextSource? Find(string key) => _sources.FirstOrDefault(s => string.Equals(s.Key, key, StringComparison.Ordinal));

    /// <summary>Every source as Settings shows it.</summary>
    public async Task<IReadOnlyList<ContextSourceState>> States(CancellationToken ct)
    {
        var states = await Task.WhenAll(_sources.Select(s => s.State(ct))).ConfigureAwait(false);
        return states;
    }

    /// <summary>The repositories a meeting may name, with the spoken aliases (<see cref="ContextOptions.Aliases"/>).</summary>
    public async Task<RepositoryNames> Names(CancellationToken ct)
    {
        // A source signed in to (or out of) since they were read has them read again.
        if (_names is { } kept && clock.GetUtcNow() - kept.At < NamesFor && string.Equals(kept.Configured, Configured(), StringComparison.Ordinal))
            return kept.Names;
        await _reading.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var configured = Configured();
            if (_names is { } again && clock.GetUtcNow() - again.At < NamesFor && string.Equals(again.Configured, configured, StringComparison.Ordinal))
                return again.Names;
            var known = new List<KnownRepository>();
            foreach (var source in _sources.Where(s => s.Configured))
            {
                try
                {
                    known.AddRange(await source.Repositories(ct).ConfigureAwait(false));
                }
                catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
                {
                    log.LogWarning(e, "{Source} didn't list its repositories; its names are left out until the next read", source.Name);
                }
            }
            var names = new RepositoryNames(known, options.Value.Context.Aliases);
            _names = (names, clock.GetUtcNow(), configured);
            return names;
        }
        finally
        {
            _reading.Release();
        }
    }

    /// <summary>One card for <paramref name="target"/>: each configured source's facet, in their order.</summary>
    public async Task<ContextCard> Look(ContextRef target, CancellationToken ct, bool fresh = false)
    {
        if (!fresh && _cards.TryGetValue(target.Key, out var kept) && clock.GetUtcNow() - kept.At < CardsFor)
            return kept.Card;
        var facets = await Task.WhenAll(_sources.Where(s => s.Configured && s.Knows(target)).Select(s => Facet(s, target, ct))).ConfigureAwait(false);
        var card = ContextCard.Of(target, facets);
        _cards[target.Key] = (card, clock.GetUtcNow());
        return card;
    }

    /// <summary>
    /// What waits on you in every configured source that gives briefs, merged (<see cref="ContextBrief.Merge"/>). A source
    /// that fails is left out and named in <see cref="ContextBrief.Problems"/>.
    /// </summary>
    public async Task<ContextBrief> Brief(BriefAsk ask, CancellationToken ct, bool fresh = false)
    {
        if (!fresh && _briefs.TryGetValue(ask.Key, out var kept) && clock.GetUtcNow() - kept.At < BriefFor)
            return kept.Brief;
        var giving = _sources.Where(s => s.Configured && s is IGivesBriefs { GivesBriefs: true }).ToList();
        if (giving.Count == 0)
            return ContextBrief.None;
        var problems = new List<BriefProblem>();
        var answers = await Task.WhenAll(giving.Select(async source =>
        {
            try
            {
                return await ((IGivesBriefs)source).Brief(ask, ct).ConfigureAwait(false);
            }
            catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                log.LogWarning(e, "{Source} couldn't say what waits on you", source.Name);
                lock (problems)
                    problems.Add(new BriefProblem(source.Key, source.Name, ContextProblems.Failed));
                return (IReadOnlyList<BriefItem>)[];
            }
        })).ConfigureAwait(false);
        var brief = new ContextBrief
        {
            Sources = giving.Select(s => s.Key).ToList(), Items = ContextBrief.Merge(answers),
            Problems = problems.OrderBy(p => giving.FindIndex(s => string.Equals(s.Key, p.Source, StringComparison.Ordinal))).ToList(),
        };
        _briefs[ask.Key] = (brief, clock.GetUtcNow());
        return brief;
    }

    /// <summary>Forgets what was read: after a sign-in or a sign-out, the names, cards and briefs are read again.</summary>
    public void Forget()
    {
        _names = null;
        _cards.Clear();
        _briefs.Clear();
    }

    /// <summary>The keys of the sources set up now, for telling whether the names were read with the same ones.</summary>
    private string Configured() => string.Join(' ', _sources.Where(s => s.Configured).Select(s => s.Key));

    private async Task<ContextFacet> Facet(IContextSource source, ContextRef target, CancellationToken ct)
    {
        try
        {
            return await source.Look(target, ct).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            log.LogWarning(e, "{Source} couldn't look up {Ref}", source.Name, target);
            return ContextFacet.Missing(source, ContextProblems.Failed);
        }
    }
}
