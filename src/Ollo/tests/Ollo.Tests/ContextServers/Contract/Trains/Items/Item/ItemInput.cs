namespace Ollo.Tests.ContextServers.Contract.Items.Item;

/// <summary>The arguments of Query.item.</summary>
public record ItemInput
{
    public required string Owner { get; init; }

    public required string Repo { get; init; }

    public required int Number { get; init; }
}
