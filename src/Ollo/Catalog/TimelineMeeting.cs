using Ollo.Machines;

namespace Ollo.Catalog;

public sealed record TimelineMeeting
{
    public required string Sha256 { get; init; }

    public required string FileName { get; init; }

    /// <summary>The meeting machine's state: Announced, WaitingForTools, Transcribing, Transcribed, TranscribeFailed, Cancelled, Discarded…</summary>
    public required string State { get; init; }

    public double? AudioSeconds { get; init; }

    public int? Speakers { get; init; }

    /// <summary>The summary's one-sentence gist, once summarized.</summary>
    public string? Gist { get; init; }

    public required DateTimeOffset AnnouncedAt { get; init; }

    public required DateTimeOffset UpdatedAt { get; init; }

    public DateTimeOffset? RecordedAt { get; init; }

    public string? Title { get; init; }

    public string? ProjectKey { get; init; }

    public required IReadOnlyList<string> Tags { get; init; }

    public string? Notes { get; init; }

    /// <summary>The action items ticked done, by their text.</summary>
    public IReadOnlyList<string> Done { get; init; } = [];

    /// <summary>The names you gave the transcript's speakers.</summary>
    public IReadOnlyList<SpeakerName> SpeakerNames { get; init; } = [];

    /// <summary>Your notes at moments in the meeting, in time order.</summary>
    public IReadOnlyList<Mark> Marks { get; init; } = [];

    /// <summary>The summary's items kept or dismissed after the meeting.</summary>
    public IReadOnlyList<ReviewedItem> Reviewed { get; init; } = [];

    /// <summary>The tags the summarizer has ever added (a removed one is not added again).</summary>
    public IReadOnlyList<string> AutoTagged { get; init; } = [];

    /// <summary>The meeting type chosen for this meeting (its key); null follows the project's.</summary>
    public string? MeetingType { get; init; }

    public required bool Archived { get; init; }
}
