namespace Ollo.Trains.Settings;

/// <summary>One of the app's settings, as it is running now.</summary>
public sealed record SettingView
{
    /// <summary>The setting's name in appsettings.json's <c>Ollo</c> section ("KeepAudio").</summary>
    public required string Name { get; init; }

    /// <summary>How to set it in the environment ("Ollo__KeepAudio").</summary>
    public required string Variable { get; init; }

    /// <summary>The value in use; null when unset. A secret's value is never sent, only whether it is set.</summary>
    public string? Value { get; init; }

    public string? Default { get; init; }

    /// <summary>True when the value differs from the built-in default (or a secret is set).</summary>
    public required bool Changed { get; init; }

    public required bool Secret { get; init; }

    public required string Description { get; init; }
}
