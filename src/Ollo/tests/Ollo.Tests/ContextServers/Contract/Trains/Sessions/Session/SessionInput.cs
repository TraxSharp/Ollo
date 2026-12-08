namespace Ollo.Tests.ContextServers.Contract.Sessions.Session;

/// <summary>The arguments of Query.session.</summary>
public record SessionInput
{
    public required string Id { get; init; }
}
