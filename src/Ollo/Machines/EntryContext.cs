using System.ComponentModel.DataAnnotations;
using System.Text.Json.Nodes;
using Trax.StateMachine;
using Trax.StateMachine.Persistence;
using static Trax.StateMachine.Rules;

namespace Ollo.Machines;

/// <summary>
/// How the user has filed one meeting: its title, when it was recorded, its project, tags and notes. Keyed by the
/// same SHA-256 as the meeting. Null fields have not been set.
/// </summary>
public sealed record EntryContext
{
    [MinLength(64)]
    [MaxLength(64)]
    public string Sha256 { get; init; } = "";

    [MaxLength(EntryLimits.Title)]
    public string? Title { get; init; }

    /// <summary>When the recording started, as an ISO 8601 instant. Null: the timeline uses when it was announced.</summary>
    [MaxLength(40)]
    public string? RecordedAt { get; init; }

    [MaxLength(40)]
    public string? ProjectKey { get; init; }

    [MaxLength(EntryLimits.Tags)]
    public string[] Tags { get; init; } = [];

    [MaxLength(EntryLimits.Notes)]
    public string? Notes { get; init; }

    /// <summary>The action items you ticked (their text), in Obsidian or on the page. Absent on older entries.</summary>
    [MaxLength(EntryLimits.Done)]
    public string[]? Done { get; init; }

    /// <summary>The names you gave the transcript's speakers ("Speaker 1" is Dana). Absent on older entries.</summary>
    [MaxLength(EntryLimits.Speakers)]
    public SpeakerName[]? SpeakerNames { get; init; }

    /// <summary>Your notes at moments in the meeting (a link to what someone said they're working on). Absent on older entries.</summary>
    [MaxLength(EntryLimits.Marks)]
    public Mark[]? Marks { get; init; }

    /// <summary>The summary's items you kept or dismissed after the meeting. Absent on older entries.</summary>
    [MaxLength(EntryLimits.Reviewed)]
    public ReviewedItem[]? Reviewed { get; init; }

    /// <summary>The action items and decisions you filed out of the meeting, and where each went. Absent on older entries.</summary>
    [MaxLength(EntryLimits.Filed)]
    public FiledItem[]? Filed { get; init; }

    /// <summary>The meeting type you chose for this meeting (its key); null follows the project's. Absent on older entries.</summary>
    [MaxLength(MeetingTypesMachine.LongestKey)]
    public string? MeetingType { get; init; }

    /// <summary>Every tag the summarizer ever added, so a tag you removed is not added again.</summary>
    [MaxLength(100)]
    public string[]? AutoTagged { get; init; }
}
