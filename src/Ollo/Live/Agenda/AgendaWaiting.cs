using Ollo.Context;

namespace Ollo.Live.Agenda;

/// <summary>One thing waiting on you (<see cref="BriefItem"/>), as the live agenda shows it: discussed once it is named.</summary>
public sealed record AgendaWaiting
{
    public required string Source { get; init; }

    public required string SourceName { get; init; }

    /// <summary>One of <see cref="BriefKinds"/>.</summary>
    public required string Kind { get; init; }

    /// <summary><c>owner/repo#number</c>, or null when it's on no issue or pull request.</summary>
    public string? Ref { get; init; }

    public required string Title { get; init; }

    public required string Why { get; init; }

    public string? Url { get; init; }

    public DateTimeOffset? At { get; init; }

    /// <summary>Whether its issue or pull request was named in the meeting (it has a card, or had one).</summary>
    public required bool Discussed { get; init; }

    /// <summary>The id of its card on the agenda (kind <c>context</c>) while it is shown.</summary>
    public string? Item { get; init; }

    public static AgendaWaiting Of(BriefItem item, bool discussed, string? card) =>
        new()
        {
            Source = item.Source, SourceName = item.SourceName, Kind = item.Kind, Ref = item.Ref?.ToString(), Title = item.Title, Why = item.Why, Url = item.Url,
            At = item.At, Discussed = discussed, Item = card,
        };
}
