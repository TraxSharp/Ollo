using Ollo.Audio;

namespace Ollo.Cloud;

/// <summary>
/// The cloud model as configured, checked once at startup: off, or one provider at one HTTPS host, with a model for each
/// role. <see cref="Problem"/> stops the app at startup with a plain reason, as a public local model URL does.
/// </summary>
public sealed record CloudSetup
{
    public static readonly CloudSetup Off = new();

    /// <summary>A cloud model is configured, agreed to and has a key: meetings outside Keep-local projects go to it.</summary>
    public bool On { get; init; }

    /// <summary><c>anthropic</c>, <c>openai</c> or <c>custom</c>; empty when off.</summary>
    public string Provider { get; init; } = "";

    /// <summary>What the page calls it: Claude, OpenAI, or a custom API's host.</summary>
    public string Name { get; init; } = "";

    /// <summary>The API's base address, always HTTPS (such as <c>https://api.anthropic.com/v1</c>).</summary>
    public Uri? BaseUrl { get; init; }

    /// <summary>The one host Ollo may reach for it (and its port): every other public address stays refused.</summary>
    public string Host { get; init; } = "";

    public int Port { get; init; } = 443;

    public CloudApi Api { get; init; }

    public string Model { get; init; } = "";

    public string DecisionModel { get; init; } = "";

    /// <summary>The provider's embedding model, only when no local one is set; null: local embeddings, or words only.</summary>
    public string? EmbeddingModel { get; init; }

    /// <summary>Requests in flight to the provider at once.</summary>
    public int MaxConcurrent { get; init; } = 4;

    /// <summary>How long one request may take before it is given up.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromMinutes(10);

    /// <summary>Why the configuration can't be used, or null.</summary>
    public string? Problem { get; init; }

    /// <summary>Reads <c>Ollo:Cloud</c> (and whether a local embedding model is set).</summary>
    public static CloudSetup From(OlloOptions options)
    {
        var o = options.Cloud;
        var provider = o.Provider.Trim().ToLowerInvariant();
        if (provider.Length == 0)
            return Off;
        var preset = CloudPreset.For(provider);
        if (preset is null && !string.Equals(provider, "custom", StringComparison.Ordinal))
            return Refused($"Ollo:Cloud:Provider is '{o.Provider}': it must be anthropic, openai or custom (or empty for no cloud model).");
        if (string.IsNullOrWhiteSpace(o.Consent))
            return Refused("A cloud model is set (Ollo:Cloud:Provider), but nobody has agreed to what it is sent: read the warning in the Mac app's Settings or docs/using.md, then set Ollo:Cloud:Consent (ops/docker/local.sh --cloud does both).");
        if (string.IsNullOrWhiteSpace(o.ApiKey))
            return Refused("A cloud model is set (Ollo:Cloud:Provider), but it has no API key (Ollo:Cloud:ApiKey, a secret like Ollo's own keys).");
        var url = preset?.BaseUrl ?? o.Url.Trim();
        if (Address(url) is not { } address)
            return Refused($"Ollo:Cloud:Url '{o.Url}' must be an https:// address with no user, password, query or fragment, such as https://llm.example.com/v1.");
        var model = Pick(o.Model, preset?.Model);
        if (model is null)
            return Refused("A custom cloud model needs Ollo:Cloud:Model: the model's name as the API lists it.");
        return new CloudSetup
        {
            On = true,
            Provider = preset?.Key ?? "custom",
            Name = preset?.Name ?? address.IdnHost,
            BaseUrl = address,
            Host = address.IdnHost.ToLowerInvariant(),
            Port = address.Port,
            Api = preset?.Api ?? CloudApi.Compatible,
            Model = model,
            DecisionModel = Pick(o.DecisionModel, preset?.DecisionModel) ?? model,
            EmbeddingModel = string.IsNullOrWhiteSpace(options.EmbeddingModel) ? Pick(o.EmbeddingModel, preset?.EmbeddingModel) : null,
            MaxConcurrent = Math.Clamp(o.MaxConcurrent, 1, 16),
            Timeout = TimeSpan.FromMinutes(Math.Clamp(o.TimeoutMinutes, 1, 60)),
        };
    }

    /// <summary>The base address when it is plain HTTPS: no user, password, query or fragment.</summary>
    public static Uri? Address(string text)
    {
        if (!Uri.TryCreate(text, UriKind.Absolute, out var url) || !string.Equals(url.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal))
            return null;
        if (url.UserInfo.Length > 0 || url.Query.Length > 0 || url.Fragment.Length > 0 || url.IdnHost.Length == 0)
            return null;
        return new Uri(url.GetLeftPart(UriPartial.Path).TrimEnd('/'));
    }

    /// <summary>The URL of one of the API's endpoints, such as <c>messages</c>.</summary>
    public Uri Endpoint(string path) =>
        new((BaseUrl?.AbsoluteUri.TrimEnd('/') ?? "") + "/" + path);

    private static string? Pick(string set, string? preset) => string.IsNullOrWhiteSpace(set) ? preset : set.Trim();

    private static CloudSetup Refused(string why) => new() { Problem = why };
}
