using System.ComponentModel.DataAnnotations;
using System.Globalization;

namespace Ollo.Machines;

/// <summary>A note you made at a moment in the meeting: "this is what I'm working on", with a link.</summary>
public sealed record Mark
{
    /// <summary>Seconds from the start of the recording.</summary>
    public double At { get; init; }

    [MaxLength(EntryLimits.Mark)]
    public string Text { get; init; } = "";

    /// <summary>
    /// The moment as minutes:seconds ("12:34"). A time that isn't a sane moment (stored before saveMarks bounded it)
    /// reads as the nearest one rather than failing the note, the summary or a question.
    /// </summary>
    public string Stamp()
    {
        var seconds = double.IsFinite(At) ? Math.Clamp(Math.Floor(At), 0, MostSeconds) : 0;
        var t = TimeSpan.FromSeconds(seconds);
        return string.Create(CultureInfo.InvariantCulture, $"{(int)t.TotalMinutes}:{t.Seconds:00}");
    }

    /// <summary>The latest moment <see cref="Stamp"/> shows: a year.</summary>
    private const double MostSeconds = 365d * 24 * 60 * 60;
}
