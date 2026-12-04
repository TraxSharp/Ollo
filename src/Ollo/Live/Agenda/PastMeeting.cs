using System.Text.Json.Serialization;

namespace Ollo.Live.Agenda;

/// <summary>
/// An earlier meeting that named a context card's issue or pull request: when, and the decisions and action items said
/// about it there (<see cref="Ollo.Summaries.MentionNear"/>). Read on this Mac from the meetings' summaries.
/// </summary>
public sealed record PastMeeting
{
    public required EarlierMeetingRef From { get; init; }

    /// <summary>Up to <see cref="LivePast.MostItems"/>, as the notes have them.</summary>
    public required IReadOnlyList<string> Decisions { get; init; }

    public required IReadOnlyList<PastAction> Actions { get; init; }

    /// <summary>The meeting's project, for the server only: just the recording's own project's past goes to the model.</summary>
    [JsonIgnore]
    public string? ProjectKey { get; init; }
}
