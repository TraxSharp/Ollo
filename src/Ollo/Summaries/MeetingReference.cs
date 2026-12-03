namespace Ollo.Summaries;

/// <summary>
/// An issue or pull request the meeting named (<see cref="Ollo.Context.MeetingReferences"/>, no model), and where: kept with
/// the summary so an AI app can ask which meetings talked about it (<c>meetings_about</c>).
/// </summary>
public sealed record MeetingReference
{
    /// <summary><c>owner/repo#number</c>, as the sources spell the repository.</summary>
    public required string Ref { get; init; }

    /// <summary>Each turn that named it, in order, at most <see cref="Ollo.Context.MeetingReferences.MostMentions"/>.</summary>
    public required IReadOnlyList<ReferenceMention> Mentions { get; init; }
}
