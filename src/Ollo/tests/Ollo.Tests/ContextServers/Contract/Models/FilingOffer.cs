namespace Ollo.Tests.ContextServers.Contract.Models;

public record FilingOffer
{
    public required global::Ollo.Tests.ContextServers.Contract.Models.FilingKind Kind { get; init; }

    /// <summary>Opaque, sent back.</summary>
    public required string How { get; init; }

    public required string Name { get; init; }

    public required global::Ollo.Tests.ContextServers.Contract.Models.FilingTarget Target { get; init; }

    public required bool Titled { get; init; }

    public required bool Quotes { get; init; }

    /// <summary>0: no limit of the server's.</summary>
    public required int MaxLength { get; init; }
}
