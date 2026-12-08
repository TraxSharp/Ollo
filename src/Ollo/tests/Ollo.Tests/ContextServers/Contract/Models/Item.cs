namespace Ollo.Tests.ContextServers.Contract.Models;

public record Item
{
    public required global::Ollo.Tests.ContextServers.Contract.Models.ItemKind Kind { get; init; }

    public required string Title { get; init; }

    /// <summary>The server's own words.</summary>
    public string? State { get; init; }

    public string? Url { get; init; }

    /// <summary>Up to 20 are shown.</summary>
    public required global::System.Collections.Generic.IReadOnlyList<global::Ollo.Tests.ContextServers.Contract.Models.Note> Notes { get; init; }

    /// <summary>When a person waits to be asked something about the item. Feature `questions`.</summary>
    public global::Ollo.Tests.ContextServers.Contract.Models.Question? Question { get; init; }

    /// <summary>Live sessions on the item. Feature `sessions`.</summary>
    public required global::System.Collections.Generic.IReadOnlyList<global::Ollo.Tests.ContextServers.Contract.Models.SessionSummary> Sessions { get; init; }
}
