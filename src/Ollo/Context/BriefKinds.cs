namespace Ollo.Context;

/// <summary>The kinds of <see cref="BriefItem"/>, in the order the page groups them.</summary>
public static class BriefKinds
{
    /// <summary>A pull request someone asked you to review.</summary>
    public const string Review = "review";

    /// <summary>Your pull request, with changes asked for.</summary>
    public const string Changes = "changes";

    /// <summary>Your pull request (or your job), with checks failing.</summary>
    public const string Failing = "failing";

    /// <summary>A question a session or a person waits on you to answer (or a job waiting for your approval).</summary>
    public const string Question = "question";

    /// <summary>Work handed (back) to you: an issue drafted for you to look over.</summary>
    public const string Handoff = "handoff";

    /// <summary>An open issue assigned to you.</summary>
    public const string Assigned = "assigned";

    /// <summary>Anything else a source says waits on you.</summary>
    public const string Other = "other";

    public static readonly IReadOnlyList<string> Order = [Review, Changes, Failing, Question, Handoff, Assigned, Other];
}
