namespace Ollo.Cloud;

/// <summary>
/// The opt-in cloud model (<c>Ollo:Cloud</c>): off unless <see cref="Provider"/> names one and <see cref="Consent"/> is
/// set. Speech recognition never uses it, and neither does a project marked "Keep local" (<see cref="ModelRoute"/>).
/// </summary>
public sealed class CloudOptions
{
    /// <summary>
    /// <c>anthropic</c>, <c>openai</c> or <c>custom</c> (any HTTPS OpenAI-compatible API at <see cref="Url"/>); empty
    /// (the default): no cloud model, everything on the local model server.
    /// </summary>
    public string Provider { get; set; } = "";

    /// <summary>With <c>custom</c> only: the API's HTTPS base address, such as <c>https://llm.example.com/v1</c>.</summary>
    public string Url { get; set; } = "";

    /// <summary>The chat model for summaries, Ask, the live "so far" and catch-ups; empty: the provider's default.</summary>
    public string Model { get; set; } = "";

    /// <summary>The model for the typed questions (the checks after a summary, the live agenda every 20 s); empty: the provider's default.</summary>
    public string DecisionModel { get; set; } = "";

    /// <summary>
    /// The embedding model, used only when no local embedding model is set (<c>Ollo:EmbeddingModel</c>); empty: the
    /// provider's default, where it has one (Anthropic has none: search goes by words).
    /// </summary>
    public string EmbeddingModel { get; set; } = "";

    /// <summary>The provider's API key. A secret: from the keys folder or the Mac app's stdin, never logged or shown.</summary>
    public string? ApiKey { get; set; }

    /// <summary>
    /// When you agreed to what is sent (an ISO date, such as <c>2026-12-02</c>), after reading the warning: the Mac app's
    /// Settings or <c>ops/docker/local.sh --cloud</c> records it. Without it the cloud model stays off.
    /// </summary>
    public string Consent { get; set; } = "";

    /// <summary>Requests in flight to the provider at once (the local server's one-card limit doesn't apply).</summary>
    public int MaxConcurrent { get; set; } = 4;

    /// <summary>How long one request may take, in minutes, before it is given up.</summary>
    public int TimeoutMinutes { get; set; } = 10;
}
