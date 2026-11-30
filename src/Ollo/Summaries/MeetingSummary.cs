namespace Ollo.Summaries;

/// <summary>The summary as kept in <c>summaries/&lt;sha256&gt;.json</c>: the notes, and how they were made.</summary>
public sealed record MeetingSummary
{
    public required MeetingNotes Notes { get; init; }

    public required string Model { get; init; }

    /// <summary>How many parts the transcript was summarized in (1 unless it was too long for one call).</summary>
    public required int Parts { get; init; }

    public required DateTimeOffset MadeAt { get; init; }
}
