namespace Ollo.Live.Agenda;

/// <summary>What the model reads to tell which card a question in the meeting is about, and what about it: the question, and the cards in play.</summary>
public sealed record AnswerWindow
{
    /// <summary>The lines the question was asked in.</summary>
    public required string Question { get; init; }

    /// <summary>The issues and pull requests on the agenda, one a line: <c>Card1: acme/Widgets#238: Fix the zip code lookup</c>.</summary>
    public required string Cards { get; init; }

    /// <inheritdoc cref="Ollo.Trains.Live.Tag.LiveWindow.MeetingSoFar"/>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? MeetingSoFar { get; init; }
}
