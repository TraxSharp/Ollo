namespace Ollo.Summaries;

/// <summary>One model Ollo uses, as the health train last saw it on the model server.</summary>
public sealed record ModelView
{
    /// <summary><c>summaries</c>, <c>decisions</c> or <c>search</c>. With a cloud model on, a role can have two: the cloud one, and the local one Keep-local projects use.</summary>
    public required string Role { get; init; }

    public required string Name { get; init; }

    /// <summary>The model server answered and lists it: a request for it would be served.</summary>
    public required bool Connected { get; init; }

    /// <summary>
    /// What the server says about it: <c>loaded</c>, <c>unloaded</c> or <c>sleeping</c> for a llama-server router; null
    /// for a server that does not say (LM Studio, a single-model llama-server).
    /// </summary>
    public string? Status { get; init; }

    /// <summary>
    /// The opt-in cloud model serves this role (for meetings outside Keep-local projects). False: the model server on
    /// this Mac or your own network.
    /// </summary>
    public bool Cloud { get; init; }

    /// <summary>The cloud provider (Claude, OpenAI, a host) when <see cref="Cloud"/>; null otherwise.</summary>
    public string? Provider { get; init; }

    /// <summary>When the health train last asked; null before it first has.</summary>
    public DateTimeOffset? CheckedAt { get; init; }
}
