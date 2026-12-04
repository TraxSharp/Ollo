namespace Ollo.Trains.Live.Questions;

/// <summary>What the decision model reads to follow a question raised earlier in a live meeting.</summary>
public sealed record OpenQuestion
{
    /// <summary>The lines the question was raised in.</summary>
    public required string Raised { get; init; }

    /// <summary>The newest lines, which the question is about.</summary>
    public required string NewestLines { get; init; }

    /// <summary>
    /// The meeting so far (<see cref="Ollo.Live.Agenda.MeetingMemory"/>), as context; null for a model that reads only
    /// the lines (a trained decision model), and then not written at all.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? MeetingSoFar { get; init; }
}
