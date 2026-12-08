namespace Ollo.Tests.ContextServers.Contract.Models;

public record Session
{
    public required string Id { get; init; }

    public required global::Ollo.Tests.ContextServers.Contract.Models.SessionShape Shape { get; init; }

    public required string Name { get; init; }

    public required global::System.Collections.Generic.IReadOnlyList<string> People { get; init; }

    public string? WaitsOn { get; init; }

    public string? Url { get; init; }

    public required global::Ollo.Tests.ContextServers.Contract.Models.Participation Participation { get; init; }

    /// <summary>Set while JOINED; sent with every contribution.</summary>
    public string? Participant { get; init; }

    public required global::System.Collections.Generic.IReadOnlyList<global::Ollo.Tests.ContextServers.Contract.Models.SessionAction> Actions { get; init; }

    /// <summary>Up to 30 are shown.</summary>
    public required global::System.Collections.Generic.IReadOnlyList<global::Ollo.Tests.ContextServers.Contract.Models.SessionTarget> Targets { get; init; }
}
