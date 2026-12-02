using System.Globalization;
using System.Reflection;
using Ollo.Audio;
using Ollo.Cloud;
using Microsoft.Extensions.Options;
using Trax.Core.Junction;

namespace Ollo.Trains.Settings;

/// <summary>Reads every <see cref="OlloOptions"/> property (and each <c>Cloud:*</c> one) and the keys, and compares each to its default.</summary>
public class ReadSettings(IOptions<OlloOptions> options, IConfiguration configuration) : Junction<SettingsInput, SettingsView>
{
    private static readonly HashSet<string> Secrets = new(StringComparer.Ordinal) { "ModelApiKey", "Keys:User", "Keys:Sync", "Cloud:ApiKey" };

    public override Task<SettingsView> Run(SettingsInput input)
    {
        var current = options.Value;
        var defaults = new OlloOptions();
        var settings = typeof(OlloOptions)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.CanRead && p.CanWrite && p.PropertyType != typeof(CloudOptions))
            .Select(p => Setting(p.Name, Text(p.GetValue(current)), Text(p.GetValue(defaults))))
            .ToList();
        settings.AddRange(typeof(CloudOptions)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.CanRead && p.CanWrite)
            .Select(p => Setting($"Cloud:{p.Name}", Text(p.GetValue(current.Cloud)), Text(p.GetValue(defaults.Cloud)))));
        settings.Add(Setting("KeysDir", configuration[$"{OlloOptions.Section}:KeysDir"], fallback: null));
        settings.Add(Setting("Keys:User", configuration[$"{OlloOptions.Section}:Keys:User"], fallback: null));
        settings.Add(Setting("Keys:Sync", configuration[$"{OlloOptions.Section}:Keys:Sync"], fallback: null));
        return Task.FromResult(new SettingsView { Settings = settings, KeepAudio = current.KeepAudio });
    }

    private static SettingView Setting(string name, string? value, string? fallback)
    {
        var secret = Secrets.Contains(name);
        var set = !string.IsNullOrEmpty(value);
        return new SettingView
        {
            Name = name,
            Variable = $"{OlloOptions.Section}__{name.Replace(":", "__", StringComparison.Ordinal)}",
            Value = secret ? (set ? "set" : null) : value,
            Default = fallback,
            Changed = secret ? set : !string.Equals(value, fallback, StringComparison.Ordinal),
            Secret = secret,
            Description = SettingNotes.About.GetValueOrDefault(name, ""),
        };
    }

    private static string? Text(object? value) =>
        value switch
        {
            null => null,
            bool b => b ? "true" : "false",
            IFormattable f => f.ToString(format: null, CultureInfo.InvariantCulture),
            _ => value.ToString(),
        };
}
