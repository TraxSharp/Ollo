namespace Ollo.Context;

/// <summary>
/// What the meeting seems to have settled for a source's waiting question (<see cref="ContextFacet.Question"/>): the
/// option the room agreed on, or, for a question that takes words, the lines that answer it. Only ever a suggestion:
/// nothing is sent until you press it.
/// </summary>
public sealed record ContextSuggestion
{
    /// <summary>The source whose question it is (<see cref="ContextFacet.Source"/>).</summary>
    public required string Source { get; init; }

    /// <summary>The question it answers (<see cref="ContextQuestion.Id"/>): a suggestion for a question since answered or replaced is not shown.</summary>
    public required string Question { get; init; }

    /// <summary>The option's label; null for a question that takes words.</summary>
    public string? Option { get; init; }

    /// <summary>For a question that takes words: what was said that answers it, to send or edit.</summary>
    public string? Words { get; init; }

    /// <summary>How sure the model was, 0 to 1.</summary>
    public required double Confidence { get; init; }

    /// <summary>Seconds from Record where it was said.</summary>
    public required double At { get; init; }
}
