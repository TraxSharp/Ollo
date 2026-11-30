namespace Ollo.Trains.Settings;

public sealed record SettingsView
{
    public required IReadOnlyList<SettingView> Settings { get; init; }

    /// <summary>Whether recordings are kept after their transcript is written, so the page can offer playback.</summary>
    public required bool KeepAudio { get; init; }
}
