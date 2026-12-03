namespace Ollo.Context;

/// <summary>
/// One way a source takes work out of a meeting: GitHub's new issue (in a repository) or comment (on a reference), or
/// a context server's own (its <c>GET /ollo/v1/filing</c> offers).
/// </summary>
/// <param name="How">Short and stable, the source's own: <c>issue</c>, <c>comment</c>, or a context server's opaque value.</param>
/// <param name="Name">What the picker calls it, before its target: "New issue", "Comment".</param>
/// <param name="OnRef">It goes on an issue or pull request (<see cref="FilingTarget.Ref"/>); otherwise in a repository.</param>
/// <param name="Titled">It has a title of its own, which you may change before it is sent.</param>
/// <param name="Quotes">Its text may quote the lines the item was said in (<see cref="FilingText.Body(WorkToFile, FilingOption)"/>).</param>
/// <param name="MaxLength">The most characters its text may have; 0: no limit but Ollo's own.</param>
public sealed record FilingOption(string How, string Name, bool OnRef, bool Titled, bool Quotes = true, int MaxLength = 0);
