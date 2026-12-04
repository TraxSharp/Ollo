namespace Ollo.Trains.Live.Owner;

/// <summary>What the decision model reads to tell who took on a task in a live meeting: the lines it was taken on in.</summary>
public sealed record TakenOn
{
    /// <summary>A few lines before, for who is talking to whom.</summary>
    public required string Before { get; init; }

    /// <summary>The lines the task was taken on in, each marked You or Call.</summary>
    public required string Lines { get; init; }

    /// <summary>
    /// The meeting so far (<see cref="Ollo.Live.Agenda.MeetingMemory"/>), as context; null for a model that reads only
    /// the lines (a trained decision model), and then not written at all.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? MeetingSoFar { get; init; }
}
