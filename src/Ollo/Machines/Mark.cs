using System.ComponentModel.DataAnnotations;

namespace Ollo.Machines;

/// <summary>A note you made at a moment in the meeting: "this is what I'm working on", with a link.</summary>
public sealed record Mark
{
    /// <summary>Seconds from the start of the recording.</summary>
    public double At { get; init; }

    [MaxLength(EntryLimits.Mark)]
    public string Text { get; init; } = "";
}
