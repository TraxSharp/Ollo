namespace Ollo.Trains.Marks;

/// <summary>The latest moment a note at a moment may be at.</summary>
public static class MarkBound
{
    /// <summary>The latest a note may be while the recording's length isn't known yet (it is still being made).</summary>
    private const double MostSeconds = 24 * 60 * 60;

    /// <summary>A note may sit a little past the end: an imported meeting's length is rounded to the minute.</summary>
    private const double PastTheEnd = 60;

    /// <summary>A little past the end of the recording, or a day while its length isn't known.</summary>
    public static double Latest(double? audioSeconds) => audioSeconds is { } seconds ? seconds + PastTheEnd : MostSeconds;
}
