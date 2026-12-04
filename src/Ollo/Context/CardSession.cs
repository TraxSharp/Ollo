using System.Text.Json.Serialization;

namespace Ollo.Context;

/// <summary>A live working session on a card's item, from one source, and whether this meeting joined it.</summary>
public sealed record CardSession
{
    public required string Source { get; init; }

    public required string SourceName { get; init; }

    public required WorkSession Session { get; init; }

    /// <summary>The participant id the server gave when the person joined; never shown.</summary>
    [JsonIgnore]
    public string? Participant { get; init; }

    public bool Joined => Participant is not null;

    /// <summary>Links to what the person sent to it from this meeting (or the session's own, when the server gives none).</summary>
    public IReadOnlyList<string> Sent { get; init; } = [];
}
