namespace Ollo.Trains.Live.Sections;

/// <summary>What the decision model reads to match a live meeting's newest lines to one section of its type.</summary>
public sealed record SectionWindow
{
    /// <summary>The section's heading, such as Blockers.</summary>
    public required string Section { get; init; }

    /// <summary>What goes in the section, as the meeting type says.</summary>
    public required string Description { get; init; }

    public required string Before { get; init; }

    /// <summary>The newest lines, which the question is about.</summary>
    public required string LastLines { get; init; }

    /// <summary>
    /// The meeting so far (<see cref="Ollo.Live.Agenda.MeetingMemory"/>), as context; null for a model that reads only
    /// the lines (a trained decision model), and then not written at all.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? MeetingSoFar { get; init; }
}
