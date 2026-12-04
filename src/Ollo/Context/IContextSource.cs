namespace Ollo.Context;

/// <summary>
/// An outside service a live meeting looks things up in: an add-on. Every source answers for the same references
/// (<see cref="ContextRef"/>, found once for all of them by <see cref="ContextSpotter"/>), each with what it knows
/// (<see cref="ContextFacet"/>), and <see cref="ContextSources"/> puts their answers side by side on one card.
/// </summary>
/// <remarks>
/// A new source is a class registered as an <see cref="IContextSource"/> (<see cref="ContextSetup.AddContextSources"/>):
/// nothing else changes. It reaches only its own host (<see cref="ContextConnections"/>) and is sent only references,
/// never the transcript. It may also take answers back (<see cref="IAnswersQuestions"/>), and a meeting's action items
/// and decisions, when you file them (<see cref="IFilesWork"/>).
/// </remarks>
public interface IContextSource
{
    /// <summary>Short and stable: <c>github</c>, <c>server:tracker.example.org</c>.</summary>
    string Key { get; }

    /// <summary>What the page calls it: GitHub, Tracker.</summary>
    string Name { get; }

    /// <summary>Whether it is set up (an address, a token): a source that isn't is never asked.</summary>
    bool Configured { get; }

    /// <summary>Where it stands now, for Settings: set up or not, signed in as whom, and why not.</summary>
    Task<ContextSourceState> State(CancellationToken ct);

    /// <summary>
    /// The repositories it knows, which a meeting may name (spoken as their names: WidgetShop, "widget shop"). Read
    /// rarely (<see cref="ContextSources"/> keeps them a while).
    /// </summary>
    Task<IReadOnlyList<KnownRepository>> Repositories(CancellationToken ct);

    /// <summary>Whether it can know <paramref name="target"/> at all: a Jira issue only Jira, the rest every other source. A source that can't is never asked.</summary>
    bool Knows(ContextRef target) => !target.IsJira;

    /// <summary>What it knows of one reference; a facet with a <see cref="ContextFacet.Problem"/> when it can't say.</summary>
    Task<ContextFacet> Look(ContextRef target, CancellationToken ct);
}
