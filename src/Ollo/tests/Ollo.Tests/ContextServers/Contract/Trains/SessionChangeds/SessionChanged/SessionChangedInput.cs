namespace Ollo.Tests.ContextServers.Contract.SessionChangeds.SessionChanged;

/// <summary>The arguments of Subscription.sessionChanged.</summary>
public record SessionChangedInput
{
    public required string Id { get; init; }

    public required string Participant { get; init; }
}
