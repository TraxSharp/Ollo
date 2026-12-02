namespace Ollo.Cloud;

/// <summary>A provider Ollo knows: its fixed address, request shape and default model for each role.</summary>
public sealed record CloudPreset(string Key, string Name, string BaseUrl, CloudApi Api, string Model, string DecisionModel, string? EmbeddingModel)
{
    /// <summary>
    /// Anthropic, through its own Messages API (its OpenAI-compatible endpoint doesn't enforce a JSON schema): Claude
    /// Opus 5.5 writes the notes and answers Ask; Claude Haiku 5.5, a fortieth of the price, answers the frequent small
    /// questions. Anthropic has no embedding model.
    /// </summary>
    public static readonly CloudPreset Anthropic = new("anthropic", "Claude", "https://api.anthropic.com/v1", CloudApi.Anthropic, "claude-opus-5-5", "claude-haiku-5-5", EmbeddingModel: null);

    /// <summary>OpenAI: GPT-6.2 Sol for the notes, GPT-6 Luna for the questions, text-embedding-3-small for search.</summary>
    public static readonly CloudPreset OpenAI = new("openai", "OpenAI", "https://api.openai.com/v1", CloudApi.OpenAI, "gpt-6.2-sol", "gpt-6-luna", "text-embedding-3-small");

    /// <summary>The preset for a provider's key, or null (custom, or not a provider).</summary>
    public static CloudPreset? For(string provider) =>
        provider.Trim().ToLowerInvariant() switch
        {
            "anthropic" => Anthropic,
            "openai" => OpenAI,
            _ => null,
        };
}
