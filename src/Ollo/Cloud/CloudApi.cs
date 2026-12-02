namespace Ollo.Cloud;

/// <summary>Which request shape a cloud provider takes.</summary>
public enum CloudApi
{
    /// <summary>Anthropic's own Messages API (<c>POST /v1/messages</c>), with structured outputs.</summary>
    Anthropic,

    /// <summary>OpenAI's Chat Completions (<c>POST /v1/chat/completions</c>) for its reasoning models.</summary>
    OpenAI,

    /// <summary>Any other OpenAI-compatible API, asked the way the local model server is.</summary>
    Compatible,
}
