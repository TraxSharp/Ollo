using Ollo.Audio;

namespace Ollo.Obsidian;

internal static class Zones
{
    /// <summary>The configured time zone, or UTC when it is not one this system knows.</summary>
    public static TimeZoneInfo Of(OlloOptions options) =>
        TimeZoneInfo.TryFindSystemTimeZoneById(options.TimeZone, out var zone) ? zone : TimeZoneInfo.Utc;
}
