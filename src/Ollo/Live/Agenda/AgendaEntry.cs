namespace Ollo.Live.Agenda;

/// <summary>One item as the agenda keeps it: what <see cref="AgendaItem"/> shows, and what the checks need.</summary>
internal sealed class AgendaEntry
{
    public required string Id { get; init; }

    public required string Kind { get; init; }

    /// <summary>As heard or as stored (corrections are applied when it is shown).</summary>
    public required string Text { get; init; }

    public double? At { get; init; }

    public required string Status { get; set; }

    public double? StatusAt { get; set; }

    public string? Owner { get; init; }

    public string? Section { get; init; }

    public EarlierMeetingRef? From { get; init; }

    /// <summary>For a Brief item: the project whose memory it came from (a live check asks about it only for that project).</summary>
    public string? Project { get; init; }

    public string? Now { get; init; }

    public required double Probability { get; set; }

    /// <summary>The run whose decision made the item or last moved it (its trax.metadata id), for a keep or dismiss to name.</summary>
    public long? Run { get; set; }

    public bool Kept { get; set; }

    public bool Dismissed { get; set; }

    /// <summary>How many ticks have asked about it (open questions and Brief items), so the least asked go first.</summary>
    public int Asked { get; set; }

    /// <summary>For a new action or decision: whether its follow-up question (who took it on, does it reverse one) was asked.</summary>
    public bool FollowedUp { get; set; }

    /// <summary>The live lines it was raised in, for the follow-up question.</summary>
    public string? Lines { get; init; }

    public string? Before { get; init; }

    /// <summary>context: the reference's key (<see cref="Ollo.Context.ContextRef.Key"/>), so it is looked up once a meeting.</summary>
    public string? Ref { get; init; }

    /// <summary>context: what the sources know, once they answered.</summary>
    public Ollo.Context.ContextCard? Card { get; set; }

    /// <summary>context: the last question asked about it in the meeting, answered from its sources.</summary>
    public Ollo.Context.ContextReply? Reply { get; set; }

    /// <summary>context: the live working sessions on it, from the sources that run them (<see cref="Ollo.Context.IRunsSessions"/>).</summary>
    public IReadOnlyList<Ollo.Context.CardSession> Sessions { get; set; } = [];

    /// <summary>context: earlier meetings that named it, newest first (<see cref="LivePast"/>); empty until they're read.</summary>
    public IReadOnlyList<PastMeeting> Past { get; set; } = [];

    /// <summary>context: what the meeting seems to have settled for a source's waiting question, once a check thinks so.</summary>
    public Ollo.Context.ContextSuggestion? Suggestion { get; set; }

    /// <summary>action, decision: where you filed it out of the meeting (changed under the agenda's lock).</summary>
    public List<Ollo.Context.FiledWork> Filed { get; } = [];

    public AgendaItem View(Func<string, string> fix) =>
        new()
        {
            Id = Id, Kind = Kind, Text = fix(Text), At = At, Status = Status, StatusAt = StatusAt, Owner = Owner is null ? null : fix(Owner),
            Section = Section, From = From, Now = Now is null ? null : fix(Now), Probability = Math.Round(Probability, 3, MidpointRounding.AwayFromZero), Kept = Kept,
            Card = Card, Suggestion = Card?.Facets.Any(f => f.Question?.Id is { } q && string.Equals(q, Suggestion?.Question, StringComparison.Ordinal)) == true ? Suggestion : null,
            Filed = [.. Filed], Past = Past, Reply = Reply, Sessions = Sessions,
        };
}
