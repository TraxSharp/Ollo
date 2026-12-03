namespace Ollo.Context.Servers;

/// <summary>What a context server says of itself (<c>GET /ollo/v1</c>): its name, its protocol version, and its optional parts.</summary>
public sealed record ContextServerAbout(string Name, int Version, IReadOnlyList<string> Features)
{
    /// <summary>Whether it has <paramref name="feature"/> (<c>questions</c>, <c>filing</c>, <c>brief</c>): a missing one is never called.</summary>
    public bool Has(string feature) => Features.Contains(feature, StringComparer.Ordinal);
}
