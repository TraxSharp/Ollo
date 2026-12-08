namespace Ollo.Tests.ContextServers.Contract.Models;

// The host reads and writes each member in UPPER_SNAKE: PullRequest is PULL_REQUEST.
public enum BriefKind
{
    Review,
    Changes,
    Failing,
    Question,
    Handoff,
    Assigned,
    Other,
}
