using System.ComponentModel.DataAnnotations;

namespace Ollo.Machines;

/// <summary>One of a transcript's speaker labels ("Speaker 1", "You") and the name you gave it.</summary>
public sealed record SpeakerName
{
    [MaxLength(EntryLimits.SpeakerName)]
    public string Label { get; init; } = "";

    [MaxLength(EntryLimits.SpeakerName)]
    public string Name { get; init; } = "";

    /// <summary>The name for <paramref name="label"/>, or the label itself when it has none.</summary>
    public static string For(IReadOnlyList<SpeakerName>? names, string label) =>
        names?.FirstOrDefault(n => string.Equals(n.Label, label, StringComparison.Ordinal))?.Name ?? label;
}
