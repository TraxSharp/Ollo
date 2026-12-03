namespace Ollo.Context;

/// <summary>
/// A source that can say what waits on you there, before a meeting and at its start: reviews asked of you, your pull
/// requests sent back or failing, issues assigned to you, questions and handoffs waiting on you. <see cref="ContextSources.Brief"/>
/// puts every source's together.
/// </summary>
public interface IGivesBriefs
{
    /// <summary>Whether it gives briefs now (a context server only when it says it has them); true unless it says otherwise.</summary>
    bool GivesBriefs => true;

    /// <summary>
    /// What waits on the person signed in to it, newest first, limited to <see cref="BriefAsk.Repositories"/> when it
    /// names any. Throws when it can't say; the other sources still answer.
    /// </summary>
    Task<IReadOnlyList<BriefItem>> Brief(BriefAsk ask, CancellationToken ct);
}
