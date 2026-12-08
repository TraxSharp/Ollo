namespace Ollo.Tests.ContextServers.Contract.Models;

public record Brief
{
    public required global::System.Collections.Generic.IReadOnlyList<global::Ollo.Tests.ContextServers.Contract.Models.BriefItem> Items { get; init; }

    /// <summary>A repository the server couldn't read, in the server's words.</summary>
    public required global::System.Collections.Generic.IReadOnlyList<string> Errors { get; init; }
}
