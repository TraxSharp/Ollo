namespace Ollo.Live.Agenda;

/// <summary>What the model reads to say whether a meeting settled a source's question: the question, and the newest lines.</summary>
public sealed record SettleWindow
{
    public required string Question { get; init; }

    public required string Before { get; init; }

    public required string LastLines { get; init; }

    /// <summary>
    /// The meeting so far (<see cref="Ollo.Live.Agenda.MeetingMemory"/>), as context; null for a model that reads only
    /// the lines (a trained decision model), and then not written at all.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? MeetingSoFar { get; init; }
}
