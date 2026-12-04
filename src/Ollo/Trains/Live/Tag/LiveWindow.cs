namespace Ollo.Trains.Live.Tag;

/// <summary>What the decision model reads live: the newest lines, and a few before them for context.</summary>
public sealed record LiveWindow
{
    public required string Before { get; init; }

    /// <summary>The last lines, which the questions are about.</summary>
    public required string LastLines { get; init; }

    /// <summary>
    /// The meeting so far (<see cref="Ollo.Live.Agenda.MeetingMemory"/>), as context; null for a model that reads only
    /// the lines (a trained decision model), and then not written at all.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? MeetingSoFar { get; init; }
}
